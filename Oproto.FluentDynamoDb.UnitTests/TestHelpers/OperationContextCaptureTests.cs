using Oproto.FluentDynamoDb.Context;
namespace Oproto.FluentDynamoDb.UnitTests.TestHelpers;
public class OperationContextCaptureTests
{
    [Fact]
    public async Task CaptureAsync_IgnoresContextRaisedFromAnotherFlow_AndReturnsOwnContext()
    {
        var gate = new TaskCompletionSource();
        var ownContext = new OperationContextData { OperationType = "Own", TableName = "own-table" };
        var foreignContext = new OperationContextData { OperationType = "Foreign", TableName = "foreign-table" };
        var capture = OperationContextCapture.CaptureAsync(async () =>
        {
            await gate.Task.ConfigureAwait(false);
            DynamoDbOperationContextDiagnostics.RaiseContextAssigned(ownContext);
        });
        // Another test's operation raises its context while this capture is waiting.
        await Task.Run(() => DynamoDbOperationContextDiagnostics.RaiseContextAssigned(foreignContext));
        gate.SetResult();
        var captured = await capture;
        captured.Should().BeSameAs(ownContext);
    }
    [Fact]
    public async Task CaptureAsync_ManyConcurrentCaptures_EachReceivesItsOwnContext()
    {
        var tasks = Enumerable.Range(0, 50).Select(i => Task.Run(async () =>
        {
            var own = new OperationContextData { OperationType = "Own", TableName = $"table-{i}" };
            var captured = await OperationContextCapture.CaptureAsync(async () =>
            {
                await Task.Yield();
                DynamoDbOperationContextDiagnostics.RaiseContextAssigned(own);
                await Task.Yield();
            });
            return (own, captured);
        })).ToArray();
        var results = await Task.WhenAll(tasks);
        foreach (var (own, captured) in results)
        {
            captured.Should().BeSameAs(own);
        }
    }
    [Fact]
    public async Task CaptureAsync_OperationRaisesNothing_Throws()
    {
        var act = () => OperationContextCapture.CaptureAsync(() => Task.CompletedTask);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
