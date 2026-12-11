using System.Reflection;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The SDK surface guard of the specification (5.11, step 5): the exception types of AWSSDK.DynamoDBv2 that carry an item are
/// exactly the two that the error boundary handles. A package upgrade that adds an item-carrying exception fails this test
/// until the boundary covers it. Reflection is used here, in test code only.
/// </summary>
[Trait("Category", "BlindIndex")]
public class BlindIndexSdkSurfaceGuardTests
{
    // Exception type name -> the item-carrying properties that the boundary handles.
    private static readonly HashSet<string> Handled = new()
    {
        "ConditionalCheckFailedException.Item",
        "TransactionCanceledException.CancellationReasons",
    };

    private static bool CarriesAnItem(Type type)
    {
        if (type == typeof(AttributeValue) || type == typeof(CancellationReason))
        {
            return true;
        }
        if (type.IsGenericType)
        {
            return type.GetGenericArguments().Any(CarriesAnItem);
        }
        return type.IsArray && CarriesAnItem(type.GetElementType()!);
    }

    [Fact]
    public void TheExceptionsOfTheDynamoDbSdk_CarryAnItemOnlyWhereTheBoundaryHandlesIt()
    {
        var exceptionTypes = typeof(ConditionalCheckFailedException).Assembly.GetTypes()
            .Where(t => typeof(Exception).IsAssignableFrom(t) && t.IsPublic)
            .ToList();
        exceptionTypes.Should().Contain(typeof(ConditionalCheckFailedException)).And.Contain(typeof(TransactionCanceledException));

        var found = exceptionTypes
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => CarriesAnItem(p.PropertyType))
                .Select(p => $"{t.Name}.{p.Name}"))
            .ToHashSet();

        found.Should().BeEquivalentTo(Handled, "an exception that carries an item must be handled by BlindIndexErrorScope (specification 5.11, step 5)");
    }

    [Fact]
    public void TheCancellationReason_CarriesTheItemThatTheBoundaryRedacts()
    {
        typeof(CancellationReason).GetProperty("Item")!.PropertyType.Should().Be(typeof(Dictionary<string, AttributeValue>));
        typeof(ConditionalCheckFailedException).GetProperty("Item")!.PropertyType.Should().Be(typeof(Dictionary<string, AttributeValue>));
    }
}
