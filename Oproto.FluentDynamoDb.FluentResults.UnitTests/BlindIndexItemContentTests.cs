using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.FluentResults;

namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

/// <summary>
/// Blind index error boundary (specification, 5.11 step 7): <c>DynamoDbErrors.FromException</c> maps a
/// <see cref="TransactionCanceledException"/> to a <see cref="TransactionCancelledError"/> that copies the code or the message
/// of each cancellation reason and nothing of the item that a reason carries. The boundary has already removed the blind index
/// attributes from those items when the exception reaches this mapping.
/// </summary>
public class BlindIndexItemContentTests
{
    private const string ItemValue = "ITEM-CONTENT-a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860";

    [Fact]
    public void ATransactionCancelledError_CopiesTheCodeOrMessageOfEachReason_NotTheItem()
    {
        var exception = new TransactionCanceledException("Transaction cancelled, please refer cancellation reasons")
        {
            CancellationReasons = new List<CancellationReason>
            {
                new() { Code = "None" },
                new() { Code = "ConditionalCheckFailed", Item = new() { ["pk"] = new() { S = "p1" }, ["other"] = new() { S = ItemValue } } },
                new() { Code = "ConditionalCheckFailed", Message = "The conditional request failed", Item = new() { ["other"] = new() { S = ItemValue } } },
            },
        };

        var error = DynamoDbErrors.FromException(exception);

        var cancelled = error.Should().BeOfType<TransactionCancelledError>().Subject;
        cancelled.CancellationReasons.Should().Equal("None", "ConditionalCheckFailed", "The conditional request failed");
        cancelled.Message.Should().NotContain(ItemValue).And.NotContain("p1");
        cancelled.CancellationReasons.Should().NotContain(r => r.Contains(ItemValue));
        cancelled.Metadata.Values.Select(v => v?.ToString() ?? string.Empty).Should().NotContain(v => v.Contains(ItemValue));
    }
}
