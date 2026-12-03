using NSubstitute;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Deliberately outside the Oproto.FluentDynamoDb namespace, and every library type below is fully qualified
// (apart from the usings above, which only bring the NSubstitute and ToListAsync extension methods into scope). This project has
// global usings for Oproto.FluentDynamoDb namespaces, so qualification in this file is what keeps the sample
// from relying on them. Generated code in this project still sees the global usings; the generated KeysOnly
// record is compiled without any ambient usings in Oproto.FluentDynamoDb.ConsumerCompilationTests.
namespace KeysOnlyConsumer
{
    /// <summary>Type-based table reference for <see cref="Ticket"/>.</summary>
    public partial class TicketsTable { }

    /// <summary>
    /// Entity with a KeysOnly GSI. The generator emits <c>TicketsTable.StatusIndexKeysProjection</c>
    /// (issue #250). The attribute names are not DynamoDB reserved words because the record's projection
    /// expression is sent without expression attribute name placeholders.
    /// </summary>
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(typeof(TicketsTable))]
    public partial class Ticket
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute("pk")]
        public string Pk { get; set; } = string.Empty;

        [global::Oproto.FluentDynamoDb.Attributes.SortKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute("sk")]
        public string Sk { get; set; } = string.Empty;

        [global::Oproto.FluentDynamoDb.Attributes.GsiPartitionKey("state-index", Name = "StatusIndex", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute("state")]
        public string State { get; set; } = string.Empty;

        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute("summary")]
        public string Summary { get; set; } = string.Empty;
    }

    /// <summary>
    /// A generated KeysOnly record is queried through the index with the same
    /// <c>Query&lt;T&gt;().ToListAsync()</c> calls a hand-written projection uses.
    /// </summary>
    public class KeysOnlyIndexApiSurface
    {
        [global::Xunit.Fact]
        public async global::System.Threading.Tasks.Task KeysOnlyRecord_CanBeQueriedWithFormatStringAndWhere()
        {
            var client = global::NSubstitute.Substitute.For<global::Amazon.DynamoDBv2.IAmazonDynamoDB>();
            client.QueryAsync(
                    Arg.Any<global::Amazon.DynamoDBv2.Model.QueryRequest>(),
                    Arg.Any<global::System.Threading.CancellationToken>())
                .Returns(new global::Amazon.DynamoDBv2.Model.QueryResponse
                {
                    Items = new global::System.Collections.Generic.List<global::System.Collections.Generic.Dictionary<string, global::Amazon.DynamoDBv2.Model.AttributeValue>>
                    {
                        new()
                        {
                            ["state"] = new global::Amazon.DynamoDBv2.Model.AttributeValue { S = "open" },
                            ["pk"] = new global::Amazon.DynamoDBv2.Model.AttributeValue { S = "t-1" },
                            ["sk"] = new global::Amazon.DynamoDBv2.Model.AttributeValue { S = "meta" },
                        }
                    }
                });
            var table = new TicketsTable(client, "tickets", options: null);

            // Format string
            global::System.Collections.Generic.List<TicketsTable.StatusIndexKeysProjection> byFormat =
                await table.StatusIndex.Query<TicketsTable.StatusIndexKeysProjection>("state = {0}", "open").ToListAsync();

            var captured = (global::Amazon.DynamoDBv2.Model.QueryRequest)global::System.Linq.Enumerable.First(client.ReceivedCalls()).GetArguments()[0]!;
            global::Xunit.Assert.Equal("state-index", captured.IndexName);
            // The builder aliases the record's names (#proj0, ...): resolve them through ExpressionAttributeNames.
            var projected = global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(
                captured.ProjectionExpression.Split(new[] { ',', ' ' }, global::System.StringSplitOptions.RemoveEmptyEntries),
                alias => captured.ExpressionAttributeNames[alias]));
            global::System.Array.Sort(projected);
            global::Xunit.Assert.Equal(new[] { "pk", "sk", "state" }, projected);
            var record = global::Xunit.Assert.Single(byFormat);
            global::Xunit.Assert.Equal("open", record.State);
            global::Xunit.Assert.Equal("t-1", record.Pk);
            global::Xunit.Assert.Equal("meta", record.Sk);

            // Where with a format string
            global::System.Collections.Generic.List<TicketsTable.StatusIndexKeysProjection> byWhere =
                await table.StatusIndex.Query<TicketsTable.StatusIndexKeysProjection>().Where("state = {0}", "open").ToListAsync();
            global::Xunit.Assert.Single(byWhere);

            // Lambda overloads compile for the record. They are not executed here: the generated projection
            // metadata has no supported operations, so they currently throw UnsupportedExpressionException.
            global::System.Func<global::System.Threading.Tasks.Task<global::System.Collections.Generic.List<TicketsTable.StatusIndexKeysProjection>>> lambdaForms =
                () => table.StatusIndex.Query<TicketsTable.StatusIndexKeysProjection>(x => x.State == "open").ToListAsync();
            global::Xunit.Assert.NotNull(lambdaForms);
        }
    }
}
