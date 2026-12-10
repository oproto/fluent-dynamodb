using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;

namespace Oproto.FluentDynamoDb.UnitTests.Storage;

/// <summary>
/// Issue #395: without a JSON serializer, the upload of a <c>BlobData&lt;T&gt;</c> value that is not <c>byte[]</c> or a
/// <see cref="Stream"/> writes <c>value.ToString()</c> as UTF-8 text. A number must not take the current culture there: a
/// de-DE process wrote <c>1234,5</c> and an sv-SE process wrote U+2212 for a negative number.
/// </summary>
[Trait("Category", "Unit")]
public class BlobStorageNumericCultureTests
{
    public class DecimalHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<decimal>? Body { get; set; }
    }

    public class DoubleHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<double>? Body { get; set; }
    }

    public class FloatHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<float>? Body { get; set; }
    }

    public class IntHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<int>? Body { get; set; }
    }

    public class Int128Holder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<Int128>? Body { get; set; }
    }

    public class UInt128Holder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<UInt128>? Body { get; set; }
    }

    public class NativeIntHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<nint>? Body { get; set; }
    }

    public class NativeUIntHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<nuint>? Body { get; set; }
    }

    public class ComplexHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<System.Numerics.Complex>? Body { get; set; }
    }

    public class HalfHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<Half>? Body { get; set; }
    }

    public class StringHolder
    {
        [BlobStorage] [DynamoDbAttribute("body")] public BlobData<string>? Body { get; set; }
    }

    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "sv-SE", "fr-FR" }.Select(c => new object[] { c });

    /// <summary>
    /// Cultures for the special floating-point values: every culture writes positive infinity as U+221E (en-US and en-GB
    /// included), sv-SE and fa-IR write U+2212 in negative infinity, and fa-IR, ar-SA and ru-RU write a localized NaN.
    /// </summary>
    public static IEnumerable<object[]> SpecialValueCultures() =>
        new[] { "en-US", "en-GB", "de-DE", "sv-SE", "fr-FR", "fa-IR", "ar-SA", "ru-RU" }.Select(c => new object[] { c });

    private static string UploadedText<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(TEntity entity) where TEntity : class
    {
        var contexts = BlobStorageHelper.ExtractBlobProperties(entity, new FluentDynamoDbOptions());
        using var reader = new StreamReader(contexts.Single().Data, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string InCulture(string name, Func<string> action)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Decimal_IsUploadedWithTheInvariantCulture(string culture)
    {
        InCulture(culture, () => UploadedText(new DecimalHolder { Body = BlobData<decimal>.Create(-1234.5m) }))
            .Should().Be("-1234.5");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Double_IsUploadedWithTheInvariantCulture(string culture)
    {
        InCulture(culture, () => UploadedText(new DoubleHolder { Body = BlobData<double>.Create(-37.7749) }))
            .Should().Be("-37.7749");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Float_IsUploadedWithTheInvariantCulture(string culture)
    {
        InCulture(culture, () => UploadedText(new FloatHolder { Body = BlobData<float>.Create(-2.5f) }))
            .Should().Be("-2.5");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NegativeInt_IsUploadedWithTheHyphenMinus(string culture)
    {
        InCulture(culture, () => UploadedText(new IntHolder { Body = BlobData<int>.Create(-5) }))
            .Should().Be("-5");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NegativeInt128_IsUploadedWithTheHyphenMinus(string culture)
    {
        InCulture(culture, () => UploadedText(new Int128Holder { Body = BlobData<Int128>.Create(-1234567890123456789L) }))
            .Should().Be("-1234567890123456789");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void UInt128_IsUploadedAsPlainDigits(string culture)
    {
        InCulture(culture, () => UploadedText(new UInt128Holder { Body = BlobData<UInt128>.Create(1234567890123456789UL) }))
            .Should().Be("1234567890123456789");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NegativeNativeInt_IsUploadedWithTheHyphenMinus(string culture)
    {
        InCulture(culture, () => UploadedText(new NativeIntHolder { Body = BlobData<nint>.Create(-5) }))
            .Should().Be("-5");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NativeUInt_IsUploadedAsPlainDigits(string culture)
    {
        InCulture(culture, () => UploadedText(new NativeUIntHolder { Body = BlobData<nuint>.Create(5) }))
            .Should().Be("5");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Complex_IsUploadedWithTheInvariantCulture(string culture)
    {
        InCulture(culture, () => UploadedText(new ComplexHolder { Body = BlobData<System.Numerics.Complex>.Create(new System.Numerics.Complex(-1.5, 2.25)) }))
            .Should().Be("<-1.5; 2.25>");
    }

    [Theory]
    [MemberData(nameof(SpecialValueCultures))]
    public void DoubleSpecialValues_AreUploadedWithTheInvariantNames(string culture)
    {
        InCulture(culture, () => UploadedText(new DoubleHolder { Body = BlobData<double>.Create(double.PositiveInfinity) })).Should().Be("Infinity");
        InCulture(culture, () => UploadedText(new DoubleHolder { Body = BlobData<double>.Create(double.NegativeInfinity) })).Should().Be("-Infinity");
        InCulture(culture, () => UploadedText(new DoubleHolder { Body = BlobData<double>.Create(double.NaN) })).Should().Be("NaN");
    }

    [Theory]
    [MemberData(nameof(SpecialValueCultures))]
    public void FloatSpecialValues_AreUploadedWithTheInvariantNames(string culture)
    {
        InCulture(culture, () => UploadedText(new FloatHolder { Body = BlobData<float>.Create(float.PositiveInfinity) })).Should().Be("Infinity");
        InCulture(culture, () => UploadedText(new FloatHolder { Body = BlobData<float>.Create(float.NegativeInfinity) })).Should().Be("-Infinity");
        InCulture(culture, () => UploadedText(new FloatHolder { Body = BlobData<float>.Create(float.NaN) })).Should().Be("NaN");
    }

    [Theory]
    [MemberData(nameof(SpecialValueCultures))]
    public void HalfValues_AreUploadedWithTheInvariantCulture(string culture)
    {
        InCulture(culture, () => UploadedText(new HalfHolder { Body = BlobData<Half>.Create((Half)(-1.5)) })).Should().Be("-1.5");
        InCulture(culture, () => UploadedText(new HalfHolder { Body = BlobData<Half>.Create(Half.PositiveInfinity) })).Should().Be("Infinity");
        InCulture(culture, () => UploadedText(new HalfHolder { Body = BlobData<Half>.Create(Half.NegativeInfinity) })).Should().Be("-Infinity");
        InCulture(culture, () => UploadedText(new HalfHolder { Body = BlobData<Half>.Create(Half.NaN) })).Should().Be("NaN");
    }

    [Theory]
    [MemberData(nameof(SpecialValueCultures))]
    public void ComplexSpecialValues_AreUploadedWithTheInvariantNames(string culture)
    {
        InCulture(culture, () => UploadedText(new ComplexHolder
        {
            Body = BlobData<System.Numerics.Complex>.Create(new System.Numerics.Complex(double.PositiveInfinity, double.NaN))
        })).Should().Be("<Infinity; NaN>");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void ExponentNotation_IsUploadedWithTheInvariantCulture(string culture)
    {
        InCulture(culture, () => UploadedText(new DoubleHolder { Body = BlobData<double>.Create(-1.5e-20) })).Should().Be("-1.5E-20");
        InCulture(culture, () => UploadedText(new DoubleHolder { Body = BlobData<double>.Create(double.MaxValue) })).Should().Be("1.7976931348623157E+308");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void String_IsUploadedAsIs(string culture)
    {
        InCulture(culture, () => UploadedText(new StringHolder { Body = BlobData<string>.Create("1,5 −2") }))
            .Should().Be("1,5 −2");
    }
}
