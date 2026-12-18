using Oproto.FluentDynamoDb.Context;
namespace Oproto.FluentDynamoDb.UnitTests.TestHelpers;
/// <summary>
/// Captures the <see cref="OperationContextData"/> that a single operation assigns, without
/// picking up contexts assigned by operations that other tests run in parallel.
/// </summary>
/// <remarks>
/// <see cref="DynamoDbOperationContextDiagnostics.ContextAssigned"/> is a process-wide static
/// event, and xUnit runs test classes in parallel. A handler that takes the first event it sees
/// can receive another test's context. The event is raised synchronously in the flow that runs the
/// operation, so a per-call <see cref="AsyncLocal{T}"/> owner marker set before the operation
/// starts flows into the handler for this operation's events only. Events raised from any other
/// flow carry a different marker (or none) and are ignored.
/// </remarks>
public static class OperationContextCapture
{
    private static readonly AsyncLocal<object?> CurrentOwner = new();
    /// <summary>
    /// Runs <paramref name="operation"/> and returns the first context it assigns.
    /// </summary>
    /// <exception cref="InvalidOperationException">The operation completed without assigning a context.</exception>
    public static async Task<OperationContextData?> CaptureAsync(Func<Task> operation)
    {
        var owner = new object();
        var tcs = new TaskCompletionSource<OperationContextData?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(OperationContextData? ctx)
        {
            if (ReferenceEquals(CurrentOwner.Value, owner))
            {
                tcs.TrySetResult(ctx);
            }
        }
        DynamoDbOperationContextDiagnostics.ContextAssigned += Handler;
        CurrentOwner.Value = owner;
        try
        {
            await operation().ConfigureAwait(false);
            if (!tcs.Task.IsCompleted)
            {
                throw new InvalidOperationException(
                    "The operation completed without assigning an operation context from its own flow.");
            }
            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            DynamoDbOperationContextDiagnostics.ContextAssigned -= Handler;
            CurrentOwner.Value = null;
        }
    }
}
