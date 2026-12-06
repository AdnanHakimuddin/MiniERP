#!/usr/bin/env bash
# End-to-end smoke test against a running MiniERP API (e.g. docker compose up).
# Usage: scripts/smoke-test.sh [base-url]   (default http://localhost:8080)
set -euo pipefail
BASE="${1:-http://localhost:8080}"
API="$BASE/api/v1"
PASS=0
ok()   { PASS=$((PASS+1)); echo "  ok   $1"; }
die()  { echo "  FAIL $1"; exit 1; }
# call METHOD URL EXPECTED_STATUS [TOKEN] [JSON]  -> body in $BODY
call() {
  local method=$1 url=$2 expected=$3 token=${4:-} data=${5:-}
  local args=(-s -o /tmp/smoke-body -w '%{http_code}' -X "$method" "$url")
  [[ -n $token ]] && args+=(-H "Authorization: Bearer $token")
  [[ -n $data ]] && args+=(-H 'Content-Type: application/json' -d "$data")
  local status; status=$(curl "${args[@]}")
  BODY=$(cat /tmp/smoke-body)
  [[ $status == "$expected" ]] || die "$method $url -> $status (expected $expected): $BODY"
  ok "$method ${url#$BASE} -> $status"
}
login() { call POST "$API/auth/login" 200 "" "{\"username\":\"$1\",\"password\":\"$2\"}"; echo "$BODY" | jq -r .accessToken; }

echo "Waiting for $BASE/health ..."
for i in $(seq 1 60); do curl -sf "$BASE/health" >/dev/null && break; sleep 3; [[ $i == 60 ]] && die "API did not become healthy"; done

call GET "$BASE/health" 200
call GET "$BASE/swagger/v1/swagger.json" 200
call GET "$BASE/swagger/v2/swagger.json" 200
call GET "$API/accounts" 401
call POST "$API/auth/login" 401 "" '{"username":"admin","password":"wrong"}'

ADMIN=$(login admin 'Admin#Demo123' | tail -1)
ACC=$(login accountant 'Account#Demo123' | tail -1)
VIEWER=$(login viewer 'Viewer#Demo123' | tail -1)

call GET "$API/accounts?pageSize=50&sortBy=code" 200 "$VIEWER"
[[ $(echo "$BODY" | jq '.totalCount') -ge 12 ]] || die "expected seeded accounts"
CASH=$(echo "$BODY" | jq -r '.items[] | select(.code=="1000") | .id')
EQUITY=$(echo "$BODY" | jq -r '.items[] | select(.code=="3000") | .id')
call POST "$API/accounts" 403 "$VIEWER" '{"code":"9100","name":"x","type":"Asset"}'
call POST "$API/accounts" 400 "$ACC" '{"code":"x","name":"","type":"Asset"}'

call POST "$API/journal-entries" 422 "$ACC" "{\"date\":\"2026-06-01\",\"description\":\"unbalanced\",\"lines\":[{\"accountId\":\"$CASH\",\"debit\":100,\"credit\":0},{\"accountId\":\"$EQUITY\",\"debit\":0,\"credit\":99}]}"
call POST "$API/journal-entries" 201 "$ACC" "{\"date\":\"2026-06-01\",\"description\":\"smoke capital\",\"lines\":[{\"accountId\":\"$CASH\",\"debit\":250.75,\"credit\":0},{\"accountId\":\"$EQUITY\",\"debit\":0,\"credit\":250.75}]}"
call GET "$API/ledger/accounts/$CASH" 200 "$VIEWER"
call GET "$API/journal-entries?pageSize=5&sortBy=date&descending=true" 200 "$VIEWER"

call POST "$API/vendors" 201 "$ACC" "{\"name\":\"Smoke Vendor $RANDOM$RANDOM\"}"
VENDOR=$(echo "$BODY" | jq -r .id)
call POST "$API/bills" 201 "$ACC" "{\"vendorId\":\"$VENDOR\",\"number\":\"SMK-$RANDOM\",\"amount\":500,\"issueDate\":\"2026-05-01\",\"dueDate\":\"2026-05-31\"}"
BILL=$(echo "$BODY" | jq -r .id)
call POST "$API/bills/$BILL/approve" 200 "$ACC"
call POST "$API/bills/$BILL/approve" 422 "$ACC"
call POST "$API/bills/$BILL/payments" 422 "$ACC" '{"date":"2026-06-01","amount":600}'
call POST "$API/bills/$BILL/payments" 201 "$ACC" '{"date":"2026-06-01","amount":500}'
call GET "$API/bills/$BILL" 200 "$VIEWER"
[[ $(echo "$BODY" | jq -r .status) == "Paid" ]] || die "bill should be Paid"
call GET "$API/bills?status=Overdue" 200 "$VIEWER"

call POST "$API/customers" 201 "$ACC" "{\"name\":\"Smoke Customer $RANDOM$RANDOM\"}"
CUST=$(echo "$BODY" | jq -r .id)
call POST "$API/invoices" 201 "$ACC" "{\"customerId\":\"$CUST\",\"number\":\"SMK-INV-$RANDOM$RANDOM\",\"amount\":1200,\"issueDate\":\"2026-05-01\",\"dueDate\":\"2026-05-31\"}"
INV=$(echo "$BODY" | jq -r .id)
call POST "$API/invoices/$INV/approve" 200 "$ACC"
call POST "$API/invoices/$INV/receipts" 201 "$ACC" '{"date":"2026-06-02","amount":200}'

call GET "$API/payables/aging" 200 "$VIEWER"
call GET "$API/receivables/aging" 200 "$VIEWER"
[[ $(echo "$BODY" | jq '.rows | length') -ge 3 ]] || die "receivables aging should list seeded customers"
call GET "$BASE/api/v1/ledger/trial-balance" 200 "$VIEWER"
[[ $(echo "$BODY" | jq .isBalanced) == true ]] || die "v1 trial balance not balanced"
call GET "$BASE/api/v2/ledger/trial-balance" 200 "$VIEWER"
[[ $(echo "$BODY" | jq .isBalanced) == true && $(echo "$BODY" | jq '.groups|length') -ge 1 ]] || die "v2 trial balance wrong"

call GET "$API/audit-logs" 403 "$ACC"
call GET "$API/audit-logs?entityName=Bill&pageSize=5" 200 "$ADMIN"
[[ $(echo "$BODY" | jq .totalCount) -ge 1 ]] || die "audit log empty"
call GET "$API/accounts/00000000-0000-0000-0000-000000000001" 404 "$VIEWER"

echo "Smoke test passed: $PASS checks"
