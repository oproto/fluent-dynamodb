namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>
/// The self-check of <see cref="SpecVector"/>, the independent recomputation that the end-to-end blind index tests compare the stored
/// text with: it has to reproduce the literals of <c>docs/reference/BlindIndexSpecification.md</c> before any DynamoDB test relies on
/// it. No DynamoDB Local is needed.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexSpecVectorRecomputationTests
{
    // Each row: id, master key version (1 or 2), tenant, label, normalizer, bits, input, expected text (literals of the vector table)
    public static TheoryData<string, int, string?, string, string, int, string, string> Vectors => new()
    {
        { "V01", 1, null, "ssn_idx", "None", 256, "123-45-6789", "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860" },
        { "V02", 1, "tenant-a", "ssn_idx", "None", 256, "123-45-6789", "e4089afcd5da012e4ba971db689d4310f6174141b566bfe6302d37b69941824d" },
        { "V03", 1, "tenant-b", "ssn_idx", "None", 256, "123-45-6789", "c793ac002cad6bece2b67dfab1f1690d6e6466edbaa76654e88710eb5133a7bb" },
        { "V04", 1, null, "ssn_idx", "None", 64, "123-45-6789", "a3663c16c499ac0c" },
        { "V05", 1, null, "ssn_idx", "None", 20, "123-45-6789", "a3663" },
        { "V06", 1, null, "ssn_idx", "None", 13, "123-45-6789", "146c" },
        { "V07", 1, null, "other_idx", "None", 256, "123-45-6789", "d6aae0dc3fa525c3700a112545444562c7e51ffa1b356dc6a7a0a885c71f16ea" },
        { "V08", 1, null, "ssn_idx", "DigitsOnly", 256, "123-45-6789", "4dfd469eff1a42f1fc3b0dc9fdfe6a541537f6249720dc75d23f75002d5f21dd" },
        { "V09", 1, null, "ssn_idx", "None", 256, "123456789", "4dfd469eff1a42f1fc3b0dc9fdfe6a541537f6249720dc75d23f75002d5f21dd" },
        { "V10", 1, null, "email_idx", "Email", 256, "  Alice@Example.COM ", "bba61299360642416e2ad4ef87edf6c4282698c74b9c7a696a37d72403fc81bc" },
        { "V11", 1, null, "email_idx", "None", 256, "alice@example.com", "bba61299360642416e2ad4ef87edf6c4282698c74b9c7a696a37d72403fc81bc" },
        { "V12", 1, null, "name_idx", "None", 256, "Jos\u00E9", "be27fe3f71a2d01238df135d9f04e538d566240b1ffb34c31055129adf77697c" },
        { "V13", 1, null, "name_idx", "None", 256, "Jose\u0301", "bad9d64a287ef0573c158908a4d64be3ea1df2370886408b907002b4c7eb5ea5" },
        { "V14", 1, null, "email_idx", "Email", 256, "\u00C4\u00D6@Example.COM", "36e5dcdc6a2d1b5e723b0cbdb3cc85cd75ff4c1caca8c7600a350d6330141170" },
        { "V15", 1, null, "name_idx", "Trim", 256, "\u00A0\u3000 x \u2003\u000A", "ef4212cd224f64f8d339504ea07495bcaaac3a63647917904db49f37e22526b0" },
        { "V16", 2, null, "ssn_idx", "None", 256, "123-45-6789", "66fa3c62d10ad383217235aa4e3406ee104b4676f41e9fb14a9db1e767864729" },
        { "V17", 1, "t\u00E9nant", "ssn_idx", "None", 256, "123-45-6789", "8f3666447d314ace8b29ca893d8e7c9d972973ce5b047d9791c9c976794322e2" },
        { "V19", 1, null, "ssn_idx", "None", 256, "123-45-6789", "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860" },
        { "V21", 1, null, "name_idx", "None", 256, new string('a', 2048), "969010149a6828880b7091a8070d6b9d29a0194677ca3ef95d98f8fee5d0f5b5" },
        { "V22", 1, null, "ssn_idx", "Trim", 256, "  123-45-6789\u0009", "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860" },
        { "V23", 1, " \u0009\u00A0\u3000", "ssn_idx", "None", 256, "123-45-6789", "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860" },
    };

    [Theory]
    [MemberData(nameof(Vectors))]
    public void SpecVector_ReproducesTheSpecLiterals(string id, int keyVersion, string? tenant, string label, string normalizer, int bits, string input, string expected)
    {
        var master = keyVersion == 1 ? SpecVector.Mk1 : SpecVector.Mk2;

        var stored = SpecVector.Stored(master, tenant, label, normalizer, bits, input);

        stored.Should().Be(expected, $"vector {id} of the specification");
    }

    [Theory]
    [InlineData("DK1", null, "ssn_idx", "None", "123-45-6789", "cef44a5b51f6397e12966819a630291c030c8c17044aef47e117ce363a2587d1")]
    [InlineData("DK2", "tenant-a", "ssn_idx", "None", "123-45-6789", "f59af2b7a8658973e0c563af9407036e81ac4433c632d2b1077c4f10b1421aea")]
    [InlineData("DK3", null, "email_idx", "Email", "  Alice@Example.COM ", "df357d2892062eebdb1055f6e0be0e0f4b72d0d4ddfa658c8884aec39f6423e9")]
    public void SpecVector_DirectKeyProfile_ReproducesTheSpecLiterals(string id, string? tenant, string label, string normalizer, string input, string expected)
    {
        SpecVector.DirectKeyStored(SpecVector.Mk1, tenant, label, normalizer, 256, input).Should().Be(expected, $"vector {id} of the specification");
    }

    [Theory]
    [InlineData("V18", "None", "")]
    [InlineData("V20", "DigitsOnly", "n/a")]
    [InlineData("whitespace only with Trim", "Trim", " \t\u00A0")]
    public void SpecVector_ReturnsNull_ForAnInputThatHasNoIndex(string id, string normalizer, string input)
    {
        SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", normalizer, 256, input).Should().BeNull($"{id}: no index");
        SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", normalizer, 256, null).Should().BeNull("a null source has no index");
    }

    [Fact]
    public void SpecVector_ThrowsOnALoneSurrogate_E01()
    {
        var act = () => SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", "None", 256, "ab" + '\uD800' + "cd");

        act.Should().Throw<System.Text.EncoderFallbackException>("the encoding is strict and never substitutes U+FFFD");
    }

    [Fact]
    public void SpecVector_TruncationPadsToCeilBitsOverFourDigits()
    {
        foreach (var bits in new[] { 8, 13, 20, 64, 255, 256 })
        {
            var stored = SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", "None", bits, "123-45-6789")!;
            stored.Should().HaveLength((bits + 3) / 4).And.MatchRegex("^[0-9a-f]+$");
        }
    }
}
