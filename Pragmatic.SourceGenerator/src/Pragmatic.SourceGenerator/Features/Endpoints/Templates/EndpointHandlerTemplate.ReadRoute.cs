namespace Pragmatic.SourceGenerator.Features.Endpoints.Templates;

/// <summary>
///     The connection a read endpoint reads on (#1146): a GET or HEAD endpoint reads its database's read connection, unless it is declared
///     <c>[ReadFromPrimary]</c> or the caller wrote within the window. A database with no read connection reads its primary either way.
/// </summary>
/// <remarks>
///     <para>
///         The verb is known here, so the route is written here and not decided at run time. What is not known is whether the host gave the
///         database a read connection: that is configuration, and the route costs nothing when it did not.
///     </para>
///     <para>
///         A write the handler makes through a mutation or an action runs on the primary whatever this says: an invoker pins it. A save made
///         directly inside a GET goes to the read connection, where a replica refuses it.
///     </para>
/// </remarks>
internal sealed partial class EndpointHandlerTemplate
{
    private const string ConnectionRouting = "global::Pragmatic.Persistence.Connections.ConnectionRouting";

    private void RenderReadRoute()
    {
        if (!_model.RoutesReads || _model.HttpMethod is not ("Get" or "Head"))
            return;

        AppendLine("// A read endpoint: on the read connection, unless it reads the primary or the caller has just written.");
        var primary = _model.ReadsFromPrimary
            ? "true"
            : $"await {ConnectionRouting}.MustReadPrimaryAsync(httpContext.RequestServices, ct)";
        AppendLine($"using var __readRoute = {ConnectionRouting}.ForRead({primary});");
        AppendLine();
    }
}
