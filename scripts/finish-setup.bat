@echo off
setlocal
cd /d "%~dp0.."
echo [1/2] Installing the GitHub Actions workflow...
if not exist ".github\workflows" mkdir ".github\workflows"
copy /Y "scripts\ci.yml.template" ".github\workflows\ci.yml" >nul
echo [2/2] Restoring the commit history...
if exist ".git" (
  echo .git already exists - history restore skipped.
) else (
  git init -b main
  git fetch "scripts\minierp-history.bundle" main
  git reset --hard FETCH_HEAD
  git remote add origin https://github.com/AdnanHakimuddin/MiniERP.git
)
echo.
echo Done. Review with:  git log --oneline
echo Publish with:       git push -u origin main
pause
