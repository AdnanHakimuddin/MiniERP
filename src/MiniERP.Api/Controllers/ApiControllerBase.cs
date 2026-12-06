using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MiniERP.Api.Controllers;

public static class AppRoles
{
    public const string Admin = "Admin";
    /// <summary>Roles allowed to change data.</summary>
    public const string Writers = "Admin,Accountant";
}

/// <summary>Base for all API controllers: authenticated by default, JSON in and out.</summary>
[ApiController]
[Authorize]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
}
