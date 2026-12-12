#pragma warning disable SEC001 // the tests use [Encrypted] with an in-memory encryptor, no KMS package
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Expressions;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

// Entities and hand-written update models of the update path tests. The generated update model of a bound index leaves the
// index property out, so the tests that assign the index property, or that use a helper that the generated model does not
// offer on the source (a collection helper, a dynamic field accessor), use their own expressions and model classes.

/// <summary>An entity with dynamic fields and an [Encrypted] source, but no blind index: the control of the W26 tests.</summary>
public partial class BiDynamicPlainTable;

[DynamoDbTable(typeof(BiDynamicPlainTable))]
[EnableDynamicFields]
public partial class BiDynamicPlain
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("label")] public string? Label { get; set; }
}

/// <summary>Expressions of <see cref="BiPlain"/> that include the index property (the generated ones do not).</summary>
public class BiRawExpressions
{
    public UpdateExpressionProperty<string> Ssn { get; } = new();
    public UpdateExpressionProperty<string> SsnIndex { get; } = new();
    public UpdateExpressionProperty<string> Label { get; } = new();
}

public class BiRawModel
{
    public string? Ssn { get; set; }
    public string? SsnIndex { get; set; }
    public string? Label { get; set; }
}

/// <summary>A source declared as a list: the collection helpers are called on a property that has a blind index.</summary>
public class BiRawListExpressions
{
    public UpdateExpressionProperty<List<string>> Ssn { get; } = new();
}

public class BiRawListModel
{
    public List<string>? Ssn { get; set; }
}

/// <summary>A source declared as a set.</summary>
public class BiRawSetExpressions
{
    public UpdateExpressionProperty<HashSet<string>> Ssn { get; } = new();
}

public class BiRawSetModel
{
    public HashSet<string>? Ssn { get; set; }
}

/// <summary>The dynamic field accessor next to the plain properties, as a hand-written model assigns it.</summary>
public class BiDynRawExpressions
{
    public DynamicFieldAccessor DynamicFields { get; } = new();
    public UpdateExpressionProperty<string> Label { get; } = new();
}

public class BiDynRawModel
{
    public string? Label { get; set; }
    public object? First { get; set; }
    public object? Second { get; set; }
    public DynamicFieldCollection? DynamicFields { get; set; }
}

/// <summary>Expressions and model of <see cref="BiRotation"/> that include its second index property.</summary>
public class BiRotationRawExpressions
{
    public UpdateExpressionProperty<string> Ssn { get; } = new();
    public UpdateExpressionProperty<string> SsnIndex2 { get; } = new();
    public UpdateExpressionProperty<string> Label { get; } = new();
}

public class BiRotationRawModel
{
    public string? Ssn { get; set; }
    public string? SsnIndex2 { get; set; }
    public string? Label { get; set; }
}
