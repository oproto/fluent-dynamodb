using System.Reflection;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;
/// <summary>
/// The guard of the terminal matrix (specification 5.7, 12). It enumerates, by reflection, every public method of the Query and
/// Scan builders and every public extension method over them (or over an interface that they implement), and fails when one is
/// not classified here. A terminal or option that is added without a decision about a blind index search therefore fails this
/// test, instead of sending an unchecked request. A classified terminal names the rows of
/// <see cref="BlindIndexTerminalMatrixTests"/> that pin its decision.
/// </summary>
[Trait("Category", "BlindIndex")]
public class BlindIndexTerminalMatrixGuardTests
{
    /// <summary>What a search by a blind index does with the member.</summary>
    private enum Decision
    {
        /// <summary>A terminal that works: one request, every item re-checked.</summary>
        Works,
        /// <summary>A terminal or an option that makes a search throw before a request is sent.</summary>
        Rejected,
        /// <summary>An option of the request that a search keeps with its normal meaning (paging).</summary>
        Allowed,
        /// <summary>An option or a builder step that does not change what a search returns (it adds a name, a value or a filter).</summary>
        Neutral,
    }
    private sealed record Entry(Decision Decision, params string[] Rows);
    private static Entry Works(params string[] rows) => new(Decision.Works, rows);
    private static Entry Rejected(params string[] rows) => new(Decision.Rejected, rows);
    private static Entry Allowed(params string[] rows) => new(Decision.Allowed, rows);
    private static Entry Neutral() => new(Decision.Neutral);
    /// <summary>The classification, keyed by <c>Type.Member</c> (an extension method: <c>Class.Member(Builder)</c>).</summary>
    private static readonly Dictionary<string, Entry> Classified = new(StringComparer.Ordinal)
    {
        // ----- terminals that work: one request, every item re-checked -----
        ["EntityExecuteAsyncExtensions.ToListAsync(Query)"] = Works("Q01", "Q02"),
        ["EntityExecuteAsyncExtensions.ToListAsync(Scan)"] = Works("Q03"),
        ["ProjectionExtensions.ToListAsync(Query)"] = Works("Q04", "Q05", "R13"),
        ["ProjectionExtensions.ToDiscriminatedListAsync(Query)"] = Works("Q06", "R14"),
        // ----- options of the request that a search keeps with their normal meaning -----
        ["QueryRequestBuilder.Take"] = Allowed("Q07"),
        ["ScanRequestBuilder.Take"] = Allowed("Q07"),
        ["QueryRequestBuilder.StartAt"] = Allowed("Q08"),
        ["ScanRequestBuilder.StartAt"] = Allowed("Q08"),
        ["PaginationExtensions.Paginate(Query)"] = Allowed("Q09"),
        ["PaginationExtensions.Paginate(Scan)"] = Allowed("Q09"),
        // ----- terminals and options that a search rejects before any request is sent -----
        ["EntityExecuteAsyncExtensions.ToCompositeEntityListAsync(Query)"] = Rejected("R01"),
        ["EntityExecuteAsyncExtensions.ToCompositeEntityAsync(Query)"] = Rejected("R02"),
        ["EntityExecuteAsyncExtensions.ToCompositeEntityListAsync(Scan)"] = Rejected("R03"),
        ["QueryRequestBuilder.Count"] = Rejected("R04", "R06"),
        ["ScanRequestBuilder.Count"] = Rejected("R05"),
        ["QueryRequestBuilder.ToDynamoDbResponseAsync"] = Rejected("R07"),
        ["ScanRequestBuilder.ToDynamoDbResponseAsync"] = Rejected("R08"),
        ["QueryRequestBuilder.WithProjection"] = Rejected("R09", "R11"),
        ["ScanRequestBuilder.WithProjection"] = Rejected("R10"),
        ["QueryRequestBuilder.WithRequest"] = Rejected("R12"),
        ["ScanRequestBuilder.WithRequest"] = Rejected("R17"),
        ["QueryRequestBuilder.ToQueryRequest"] = Rejected("R15"),
        ["ScanRequestBuilder.ToScanRequest"] = Rejected("R16"),
        // ----- steps that add a name, a value or a condition: they do not change what a search returns -----
        ["QueryRequestBuilder.ForTable"] = Neutral(),
        ["QueryRequestBuilder.GetAttributeNameHelper"] = Neutral(),
        ["QueryRequestBuilder.GetAttributeValueHelper"] = Neutral(),
        ["QueryRequestBuilder.GetDynamoDbClient"] = Neutral(),
        ["QueryRequestBuilder.GetIndexName"] = Neutral(),
        ["QueryRequestBuilder.GetOptions"] = Neutral(),
        ["QueryRequestBuilder.OrderAscending"] = Neutral(),
        ["QueryRequestBuilder.OrderDescending"] = Neutral(),
        ["QueryRequestBuilder.ReturnConsumedCapacity"] = Neutral(),
        ["QueryRequestBuilder.ReturnIndexConsumedCapacity"] = Neutral(),
        ["QueryRequestBuilder.ReturnTotalConsumedCapacity"] = Neutral(),
        ["QueryRequestBuilder.ScanIndexForward"] = Neutral(),
        ["QueryRequestBuilder.SetConditionExpression"] = Neutral(),
        ["QueryRequestBuilder.SetFilterExpression"] = Neutral(),
        ["QueryRequestBuilder.UsingConsistentRead"] = Neutral(),
        ["QueryRequestBuilder.UsingIndex"] = Neutral(),
        ["QueryRequestBuilder.WithClient"] = Neutral(),
        ["QueryRequestBuilderFilterExtensions.WithFilter(Query)"] = Neutral(),
        ["ScanRequestBuilder.ForTable"] = Neutral(),
        ["ScanRequestBuilder.GetAttributeNameHelper"] = Neutral(),
        ["ScanRequestBuilder.GetAttributeValueHelper"] = Neutral(),
        ["ScanRequestBuilder.GetDynamoDbClient"] = Neutral(),
        ["ScanRequestBuilder.GetOptions"] = Neutral(),
        ["ScanRequestBuilder.ReturnConsumedCapacity"] = Neutral(),
        ["ScanRequestBuilder.ReturnIndexConsumedCapacity"] = Neutral(),
        ["ScanRequestBuilder.ReturnTotalConsumedCapacity"] = Neutral(),
        ["ScanRequestBuilder.SetFilterExpression"] = Neutral(),
        ["ScanRequestBuilder.UsingConsistentRead"] = Neutral(),
        ["ScanRequestBuilder.UsingIndex"] = Neutral(),
        ["ScanRequestBuilder.WithClient"] = Neutral(),
        ["ScanRequestBuilder.WithSegment"] = Neutral(),
        ["ScanRequestBuilderFilterExtensions.WithFilter(Scan)"] = Neutral(),
        ["WithAttributeNamesExtensions.WithAttribute(IWithAttributeNames)"] = Neutral(),
        ["WithAttributeNamesExtensions.WithAttributes(IWithAttributeNames)"] = Neutral(),
        ["WithAttributeValuesExtensions.WithValue(IWithAttributeValues)"] = Neutral(),
        ["WithAttributeValuesExtensions.WithValues(IWithAttributeValues)"] = Neutral(),
        ["WithConditionExpressionExtensions.Where(IWithConditionExpression)"] = Neutral(),
        ["WithConditionExpressionExtensions.Where(Query)"] = Neutral(),
        ["WithFilterExpressionExtensions.WithFilter(IWithFilterExpression)"] = Neutral(),
    };
    private static readonly Type[] BuilderDefinitions = { typeof(QueryRequestBuilder<>), typeof(ScanRequestBuilder<>) };
    /// <summary>The keys of every public member that a caller can use on a Query or Scan builder.</summary>
    private static IReadOnlyCollection<string> PublicSurface()
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        var interfaceDefinitions = BuilderDefinitions
            .SelectMany(b => b.GetInterfaces())
            .Select(i => i.IsGenericType ? i.GetGenericTypeDefinition() : i)
            .ToHashSet();
        foreach (var builder in BuilderDefinitions)
        {
            var name = builder.Name[..builder.Name.IndexOf('`')];
            foreach (var method in builder.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (!method.IsSpecialName)
                {
                    keys.Add($"{name}.{method.Name}");
                }
            }
        }
        foreach (var type in typeof(QueryRequestBuilder<>).Assembly.GetExportedTypes().Where(t => t.IsAbstract && t.IsSealed))
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (!method.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false))
                {
                    continue;
                }
                var target = method.GetParameters()[0].ParameterType;
                var kind = ExtensionTarget(target, interfaceDefinitions);
                if (kind != null)
                {
                    keys.Add($"{type.Name}.{method.Name}({kind})");
                }
            }
        }
        return keys;
    }
    private static string? ExtensionTarget(Type target, HashSet<Type> interfaceDefinitions)
    {
        var definition = target.IsGenericType ? target.GetGenericTypeDefinition() : target;
        if (definition == typeof(QueryRequestBuilder<>))
        {
            return "Query";
        }
        if (definition == typeof(ScanRequestBuilder<>))
        {
            return "Scan";
        }
        // a generic extension over the builder itself (this T where T : IWithX<T>) or over an interface that a builder implements
        if (definition.IsGenericParameter)
        {
            var constraint = definition.GetGenericParameterConstraints().FirstOrDefault(c => interfaceDefinitions.Contains(c.IsGenericType ? c.GetGenericTypeDefinition() : c));
            return constraint == null ? null : (constraint.IsGenericType ? constraint.GetGenericTypeDefinition() : constraint).Name.Split('`')[0];
        }
        return interfaceDefinitions.Contains(definition) ? definition.Name.Split('`')[0] : null;
    }
    [Fact]
    public void EveryPublicTerminalAndOption_OfTheQueryAndScanBuilders_IsClassifiedInTheMatrix()
    {
        var unclassified = PublicSurface().Where(k => !Classified.ContainsKey(k)).ToList();
        unclassified.Should().BeEmpty(
            "a terminal or an option of the Query or Scan builders needs a decision about a blind index search (works with the re-check, " +
            "or rejected with a message that names it, before a request is sent) and a row in BlindIndexTerminalMatrixTests; add it to the matrix. Missing: " +
            string.Join(", ", unclassified));
    }
    [Fact]
    public void TheClassification_HasNoEntryThatNoLongerExists()
    {
        var surface = PublicSurface().ToHashSet(StringComparer.Ordinal);
        Classified.Keys.Where(k => !surface.Contains(k)).Should().BeEmpty("a removed or renamed member is removed from the matrix too");
    }
    [Fact]
    public void EveryClassifiedTerminal_NamesTheRowsThatPinIt_AndTheRowsAgree()
    {
        var rows = BlindIndexTerminalMatrixTests.Rows.ToDictionary(r => r.Id.Split('-')[0], StringComparer.Ordinal);
        foreach (var (key, entry) in Classified)
        {
            if (entry.Decision == Decision.Neutral)
            {
                continue;
            }
            entry.Rows.Should().NotBeEmpty($"{key} is a terminal or an option with a decision, so a row of the matrix pins it");
            foreach (var id in entry.Rows)
            {
                rows.Should().ContainKey(id, $"{key} names the row {id}");
                // a terminal that works also names the rows that pin when it rejects (a projection without the source)
                if (entry.Decision == Decision.Rejected)
                {
                    rows[id].Works.Should().BeFalse($"{key} is rejected and the row {id} says it works");
                }
            }
            if (entry.Decision is Decision.Works or Decision.Allowed)
            {
                entry.Rows.Should().Contain(id => rows[id].Works, $"{key} works, so a row shows it working");
            }
        }
        var named = Classified.Values.SelectMany(e => e.Rows).ToHashSet(StringComparer.Ordinal);
        rows.Keys.Where(id => !named.Contains(id)).Should().BeEmpty("every row of the matrix is the decision of a classified terminal or option");
    }
}
