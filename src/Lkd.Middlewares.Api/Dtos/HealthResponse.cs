namespace Lkd.Middlewares.Api.Dtos;

/// <summary><c>{"status":"UP"}</c> — mesmo formato do Actuator do Spring Boot.</summary>
public sealed record HealthResponse(string Status);
