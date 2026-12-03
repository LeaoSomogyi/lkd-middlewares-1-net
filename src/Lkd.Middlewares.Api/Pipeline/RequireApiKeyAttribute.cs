namespace Lkd.Middlewares.Api.Pipeline;

/// <summary>
/// Marcador: a action (ou o controller inteiro) exige o header <c>X-Api-Key</c>.
/// Quem valida é o <see cref="ApiKeyFilter"/>, registrado como filtro GLOBAL do MVC:
/// ele roda em toda action, mas só cobra a chave onde encontra este atributo nos metadados
/// do endpoint. Assim o <c>/api/pipeline/trace</c> mostra <c>ApiKeyFilter(skipped: GET)</c> —
/// o paralelo exato do <c>HandlerInterceptor</c> do Spring, que é chamado e decide pular.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class RequireApiKeyAttribute : Attribute
{
}
