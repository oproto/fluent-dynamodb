using System.Reflection;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Hydration;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.UnitTests.Hydration;

/// <summary>
/// The analyzer DYNDB147 (GitHub issue #306) finds the synchronous response accessors by the internal
/// <see cref="SynchronousEntityReadAttribute"/> and names the twin as the method name plus <c>Async</c>. These tests
/// keep the set of marked methods and their twins in step with the library.
/// </summary>
[Trait("Category", "Unit")]
public class SynchronousEntityReadAttributeTests
{
    private static readonly string[] ExpectedMarkedMethods =
    {
        "BatchGetResponse.GetItem",
        "BatchGetResponse.GetItems",
        "BatchGetResponse.GetItemsRange",
        "TransactionGetResponse.GetItem",
        "TransactionGetResponse.GetItems",
        "TransactionGetResponse.GetItemsRange",
        "BatchPartiQLResponse.GetItem",
        "BatchPartiQLResponse.GetItems",
        "CompoundEntityResult.GetEntities",
        "CompoundEntityResult.GetFirstEntity",
        "OperationContextData.DeserializeRawItem",
        "OperationContextData.DeserializeRawItems",
        "OperationContextData.DeserializePreOperationValue",
        "OperationContextData.DeserializePostOperationValue",
    };

    private static IEnumerable<MethodInfo> MarkedMethods() =>
        typeof(BatchGetResponse).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttribute<SynchronousEntityReadAttribute>() != null);

    [Fact]
    public void MarkedMethods_AreTheSynchronousAccessorsOfTheResponseTypes()
    {
        MarkedMethods().Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .Should().BeEquivalentTo(ExpectedMarkedMethods);
    }

    [Fact]
    public void EveryMarkedMethod_HasAnAsyncTwin_OnTheSameType_WithTheSameTypeParameters()
    {
        foreach (var method in MarkedMethods())
        {
            var twins = method.DeclaringType!
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.Name == method.Name + "Async"
                            && m.IsGenericMethodDefinition
                            && m.GetGenericArguments().Length == method.GetGenericArguments().Length
                            && typeof(Task).IsAssignableFrom(m.ReturnType));

            twins.Should().NotBeEmpty($"{method.DeclaringType.Name}.{method.Name} is marked and needs {method.Name}Async");
        }
    }

    [Fact]
    public void MarkedMethods_AreGenericPublicInstanceMethods_WithOneEntityTypeParameter()
    {
        foreach (var method in MarkedMethods())
        {
            method.IsPublic.Should().BeTrue(method.Name);
            method.IsStatic.Should().BeFalse(method.Name);
            method.GetGenericArguments().Should().HaveCount(1, method.Name);
        }
    }

    [Fact]
    public void TheAttribute_IsNotPartOfThePublicApi()
    {
        typeof(SynchronousEntityReadAttribute).IsPublic.Should().BeFalse();
        typeof(OperationContextData).Assembly.GetExportedTypes().Should().NotContain(typeof(SynchronousEntityReadAttribute));
    }
}
