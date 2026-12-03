using Lkd.Middlewares.Api.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Lkd.Middlewares.Api.Controllers;

/// <summary>
/// Health check simples via controller, para paridade com o repo Java (<c>{"status":"UP"}</c>).
/// Em produção você provavelmente usaria <c>AddHealthChecks()</c> + <c>MapHealthChecks("/health")</c>.
/// </summary>
[ApiController]
[Route("health")]
public sealed class HealthController : ControllerBase
{
    [HttpGet]
    public ActionResult<HealthResponse> Get() => Ok(new HealthResponse("UP"));
}
