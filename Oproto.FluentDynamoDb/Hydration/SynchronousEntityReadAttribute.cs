namespace Oproto.FluentDynamoDb.Hydration;

/// <summary>
/// Marks a synchronous method that reads an entity out of a response (batch get, transaction get, PartiQL, compound
/// result, operation context). For an entity with <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties the method
/// throws, because the properties can only be read asynchronously.
/// </summary>
/// <remarks>
/// <para>
/// The source generator ships an analyzer (<c>DYNDB147</c>) that reads this attribute from the compiled library and
/// reports a call of a marked method when the entity type argument needs async hydration. The analyzer takes the name
/// of the async twin as the name of the marked method plus <c>Async</c> (<c>GetItem</c> and <c>GetItemAsync</c>), on the
/// same type with the same type parameters. Every marked method must have such a twin; a unit test checks it.
/// </para>
/// <para>
/// The attribute is internal on purpose: it is read by the analyzer from the attribute data of the method in the
/// referenced assembly, which does not need the type to be accessible, so it adds no public API. The analyzer matches
/// it by its full name, so the name and namespace must not change without changing the analyzer.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
internal sealed class SynchronousEntityReadAttribute : Attribute
{
}
