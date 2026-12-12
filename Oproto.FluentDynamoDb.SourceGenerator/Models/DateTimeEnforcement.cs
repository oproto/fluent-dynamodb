namespace Oproto.FluentDynamoDb.SourceGenerator.Models;

/// <summary>
/// How strictly the generated code treats the Kind of a DateTime.
/// NOTE: This is a duplicate of the enum in Oproto.FluentDynamoDb.Attributes for use within the source generator.
/// The numeric values are the ones of the public enum.
/// </summary>
internal enum DateTimeEnforcement
{
    /// <summary>Today's behavior. The default.</summary>
    Lenient = 0,

    /// <summary>Reserved: reports a DateTime without a declared kind. No effect yet.</summary>
    Declared = 1,

    /// <summary>Reserved: errors and a run-time check of the Kind. No effect yet.</summary>
    Strict = 2
}
