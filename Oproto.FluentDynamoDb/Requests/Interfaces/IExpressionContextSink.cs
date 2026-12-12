namespace Oproto.FluentDynamoDb.Requests.Interfaces;

/// <summary>
/// A builder that keeps the expression context of an expression-based <c>Set</c>, so that its async terminal can encrypt
/// and hash the parameters that the translation marked.
/// </summary>
internal interface IExpressionContextSink
{
    /// <summary>Stores the context that the translation of the update expression filled.</summary>
    void SetExpressionContext(Expressions.ExpressionContext context);
}
