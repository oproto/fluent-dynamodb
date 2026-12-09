using static System.DateTimeKind;
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.UnitTests.Entities;

/// <summary>Constants for the spellings of <c>DateTimeKind</c> and <c>Format</c> in <see cref="DateTimeAttributeSpellingEntity"/>.</summary>
public static class DateTimeSpellings
{
    public const System.DateTimeKind ConstKind = System.DateTimeKind.Utc;
    public const int UtcNumber = 1;
    public const string DateFormat = "yyyy-MM-dd";
    public const string Year = "yyyy";
    public const string Rest = "-MM-dd";
    public const string Prefix = "yyyy-MM-dd'T'HH";
    public const string LocalKindFormat = "yyyy-MM-ddTHH:mm:ss";
}

/// <summary>
/// GitHub issue #379: every spelling of a constant gives the same declared kind and format as the literal. A kind that is
/// spelled with a named constant, a static import, a cast, a parenthesis or a conditional is converted to UTC by a Put, like
/// <c>DateTimeKind.Utc</c>; a format that is spelled with a named constant, a concatenation, <c>nameof</c>-free interpolation
/// or a verbatim or raw string is applied like the literal.
/// </summary>
[DynamoDbTable("datetime_attribute_spellings")]
public partial class DateTimeAttributeSpellingEntity
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;

    // DateTimeKind: all of these declare Utc
    [DynamoDbAttribute("k_literal", DateTimeKind = DateTimeKind.Utc)] public DateTime KindLiteral { get; set; }
    [DynamoDbAttribute("k_full", DateTimeKind = System.DateTimeKind.Utc)] public DateTime KindFull { get; set; }
    [DynamoDbAttribute("k_using_static", DateTimeKind = Utc)] public DateTime KindUsingStatic { get; set; }
    [DynamoDbAttribute("k_const", DateTimeKind = DateTimeSpellings.ConstKind)] public DateTime KindConst { get; set; }
    [DynamoDbAttribute("k_cast", DateTimeKind = (System.DateTimeKind)1)] public DateTime KindCast { get; set; }
    [DynamoDbAttribute("k_cast_const", DateTimeKind = (System.DateTimeKind)DateTimeSpellings.UtcNumber)] public DateTime KindCastConst { get; set; }
    [DynamoDbAttribute("k_parenthesized", DateTimeKind = (DateTimeKind.Utc))] public DateTime KindParenthesized { get; set; }
    [DynamoDbAttribute("k_nullable", DateTimeKind = Utc)] public DateTime? KindNullable { get; set; }

    // Declared Local through a static import (the old reader ignored it)
    [DynamoDbAttribute("k_local_using_static", DateTimeKind = Local)] public DateTime KindLocalUsingStatic { get; set; }

    // Format: all of these declare yyyy-MM-dd
    [DynamoDbAttribute("f_literal", Format = "yyyy-MM-dd")] public DateTime FormatLiteral { get; set; }
    [DynamoDbAttribute("f_const", Format = DateTimeSpellings.DateFormat)] public DateTime FormatConst { get; set; }
    [DynamoDbAttribute("f_concat", Format = DateTimeSpellings.Year + DateTimeSpellings.Rest)] public DateTime FormatConcat { get; set; }
    [DynamoDbAttribute("f_verbatim", Format = @"yyyy-MM-dd")] public DateTime FormatVerbatim { get; set; }
    [DynamoDbAttribute("f_parenthesized", Format = ("yyyy-MM-dd"))] public DateTime FormatParenthesized { get; set; }
    [DynamoDbAttribute("f_interpolated", Format = $"{DateTimeSpellings.Year}-MM-dd")] public DateTime FormatInterpolated { get; set; }
    [DynamoDbAttribute("f_raw", Format = """yyyy-MM-dd""")] public DateTime FormatRaw { get; set; }

    // Both, spelled as constants
    [DynamoDbAttribute("kind_and_format", DateTimeKind = DateTimeSpellings.ConstKind, Format = DateTimeSpellings.DateFormat)] public DateTime Both { get; set; }
}
