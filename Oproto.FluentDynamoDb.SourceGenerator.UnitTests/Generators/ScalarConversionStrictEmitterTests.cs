using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #330, PR 4: the <c>Strict</c> rows of <see cref="ScalarConversionGoldenCases"/> hold the text that the generator emits
/// for a <c>Strict</c> <c>DateTime</c> property. These tests call the emitter methods that produce that text directly (the same
/// methods <c>MapperGenerator</c> and <c>TableGenerator</c> call) and check that each golden row contains what they return, so the
/// emitter and the table cannot drift apart. The <c>Lenient</c> rows are checked by the other emitter test classes and are not
/// touched.
/// </summary>
[Trait("Category", "Unit")]
public class ScalarConversionStrictEmitterTests
{
    private static readonly IReadOnlyList<ScalarConversionGoldenCase> Rows =
        ScalarConversionGoldenCases.All.Where(c => c.Strict).ToList();

    public static IEnumerable<object[]> RowIds() => Rows.Select(c => new object[] { c.Id });

    // The golden rows name the entity <Entity>, so the emitter is given an entity of that name and prints the same text
    private static readonly EntityModel Entity = new() { ClassName = "<Entity>" };

    private static PropertyModel Property(ScalarConversionGoldenCase row) => new()
    {
        PropertyName = "GoldenProp",
        PropertyType = row.TypeName,
        EffectiveDateTimeEnforcement = DateTimeEnforcement.Strict,
        DateTimeKind = row.Kind == null ? null : Enum.Parse<DateTimeKind>(row.Kind),
        Format = row.Format,
    };

    [Fact]
    public void TheTableHasStrictRowsForEveryStrictShape()
    {
        Rows.Select(r => r.Form).Distinct().Should().BeEquivalentTo(new[]
        {
            ScalarConversionForm.AttributeValue, ScalarConversionForm.EncryptedText, ScalarConversionForm.TimeToLive, ScalarConversionForm.TableSetKey
        });
        Rows.Select(r => r.TypeName).Distinct().Should().Contain(new[]
        {
            "DateTime", "DateTime?", "List<DateTime>", "IEnumerable<DateTime>", "Dictionary<string, DateTime>", "DateTimeOffset"
        });
        // Every declared kind, on a scalar
        Rows.Where(r => r.Form == ScalarConversionForm.AttributeValue && r.TypeName == "DateTime").Select(r => r.Kind).Distinct()
            .Should().Contain(new[] { "Utc", "Local", "Unspecified", null });
    }

    [Theory]
    [MemberData(nameof(RowIds))]
    public void TheEmitter_ReturnsTheExpressionOfTheStrictGoldenRow(string id)
    {
        var row = Rows.Single(c => c.Id == id);
        var lines = row.Expected.Replace("\r\n", "\n").Split('\n');
        var property = Property(row);
        var kind = property.DateTimeKind;
        var check = DateTimeKindCheck.ForProperty(Entity, property);
        var baseType = row.TypeName.TrimEnd('?');

        if (row.TypeName == "DateTimeOffset" || (row.Kind == null && row.Form != ScalarConversionForm.TimeToLive))
        {
            // Not a DateTime (outside the mode), or a Strict DateTime without a declared kind (the error DYNDB149): nothing is guarded
            if (row.TypeName != "DateTimeOffset")
            {
                check.Should().BeNull(id);
            }
            lines.Should().NotContain(l => l.Contains("DateTimeKindGuard"), id);
            return;
        }

        switch (row.Form)
        {
            case ScalarConversionForm.AttributeValue when row.TypeName.StartsWith("List<") || row.TypeName.StartsWith("IEnumerable<"):
                var element = ScalarConversionEmitter.AttributeValueWriteElement("DateTime", false, kind, row.Format, check);
                lines.Should().Contain(l => l.Contains(".Select((x, i) => " + element + ").ToList()"), id);
                break;
            case ScalarConversionForm.AttributeValue when row.TypeName.StartsWith("Dictionary<"):
                var value = ScalarConversionEmitter.MapValueWrite("DateTime", false, "kvp.Value", kind, row.Format, check);
                lines.Should().Contain(l => l.Contains("goldenpropMap[kvp.Key] = " + value + ";"), id);
                break;
            case ScalarConversionForm.AttributeValue:
                var scalar = ScalarConversionEmitter.AttributeValueWrite(row.TypeName, false, kind, row.Format, "typedEntity.GoldenProp", check);
                lines.Should().Contain(l => l.Contains("item[\"golden_attr\"] = " + scalar + ";"), id);
                break;
            case ScalarConversionForm.EncryptedText:
                var text = ScalarConversionEmitter.EncryptedTextWrite(baseType, "typedEntity.GoldenProp", row.TypeName.EndsWith("?"), check);
                lines.Should().Contain(l => l.Contains("GetBytes(" + text + ");"), id);
                break;
            case ScalarConversionForm.TimeToLive:
                var ttl = DateTimeKindCheck.ForTimeToLive(Entity, property)!;
                var access = row.TypeName.EndsWith("?") ? "typedEntity.GoldenProp.Value" : "typedEntity.GoldenProp";
                lines.Should().Contain(l => l.EndsWith(" | " + ttl.RequireInstant(access) + ";"), id);
                break;
            case ScalarConversionForm.TableSetKey:
                var argument = DateTimeKindCheck.ForArgument(property, "pK");
                var key = ScalarConversionEmitter.AttributeValueWrite(row.TypeName, false, kind, row.Format, "pK", argument);
                lines.Where(l => l.Contains("k[\"golden_attr\"]")).Should().NotBeEmpty(id).And
                    .OnlyContain(l => l.Contains("k[\"golden_attr\"] = " + key + ";"), id);
                break;
        }
    }

    [Fact]
    public void ALenientOrDeclaredProperty_HasNoCheck()
    {
        foreach (var mode in new[] { DateTimeEnforcement.Lenient, DateTimeEnforcement.Declared })
        {
            var property = new PropertyModel { PropertyName = "P", DateTimeKind = DateTimeKind.Utc, EffectiveDateTimeEnforcement = mode };
            DateTimeKindCheck.ForProperty(Entity, property).Should().BeNull();
            DateTimeKindCheck.ForTimeToLive(Entity, property).Should().BeNull();
            DateTimeKindCheck.ForArgument(property, "pK").Should().BeNull();
        }
    }

    [Fact]
    public void ADeclaredKind_IsTheOnlyThingTheEmitterIsGiven_SoTheDefaultCallsAreTheLenientCalls()
    {
        // The new parameter is optional: a call without it is the call of Lenient, and its text is the text of the Lenient rows
        ScalarConversionEmitter.AttributeValueWrite("DateTime", false, DateTimeKind.Utc, null, "v")
            .Should().Be("new AttributeValue { S = v.ToUniversalTime().ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture) }");
        ScalarConversionEmitter.EncryptedTextWrite("DateTime", "v", false)
            .Should().Be("v.ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture)");
    }

    [Fact]
    public void AMapOfASensitiveProperty_LeavesTheKeyOutOfTheMessage()
    {
        var property = new PropertyModel
        {
            PropertyName = "P",
            DateTimeKind = DateTimeKind.Utc,
            EffectiveDateTimeEnforcement = DateTimeEnforcement.Strict,
            Security = new SecurityInfo { IsSensitive = true }
        };
        DateTimeKindCheck.ForProperty(Entity, property)!.RequireMapValue("v", "k").Should().EndWith(", k, false)");
    }
}
