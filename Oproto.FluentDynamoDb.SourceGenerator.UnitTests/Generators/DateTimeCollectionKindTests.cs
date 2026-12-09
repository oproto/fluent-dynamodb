using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Amazon.Lambda.DynamoDBEvents;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
using SdkAttributeValue = Amazon.DynamoDBv2.Model.AttributeValue;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #380: the elements of a <c>List&lt;DateTime&gt;</c> and the values of a <c>Dictionary&lt;string, DateTime&gt;</c>
/// were written with <c>ToString("O")</c> and read with <c>RoundtripKind</c>, so the declared <c>DateTimeKind</c> and
/// <c>Format</c> were ignored and an element stored with an offset was read in the time zone of the machine. An element
/// and a map value are now written and read like a scalar property with the same declaration. Every test here compares a
/// collection property with a scalar twin that has the same declaration, and a few texts are pinned by value.
/// </summary>
/// <remarks>
/// The time zone is set through <c>TZ</c> (Unix only, see <see cref="DateTimeKindFormatRoundTripTests.WithTimeZone"/>),
/// so the tests carry the <c>TimeZone</c> trait.
/// </remarks>
[Collection("LocalTimeZone")]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DateTimeCollectionKindTests
{
    private static readonly string Ns = NextNamespace("DtCol");

    /// <summary>The declarations under test: name suffix and the arguments of <c>[DynamoDbAttribute]</c>.</summary>
    private static readonly (string Suffix, string Args)[] Declarations =
    {
        ("Utc", ", DateTimeKind = DateTimeKind.Utc"),
        ("Local", ", DateTimeKind = DateTimeKind.Local"),
        ("Unspec", ", DateTimeKind = DateTimeKind.Unspecified"),
        ("None", ""),
        ("UtcFmt", ", DateTimeKind = DateTimeKind.Utc, Format = \"yyyy-MM-dd HH:mm:ss\""),
        ("UtcO", ", DateTimeKind = DateTimeKind.Utc, Format = \"o\""),
        ("NoneFmt", ", Format = \"yyyy-MM-dd HH:mm:ss\""),
        ("NoneO", ", Format = \"o\""),
    };

    private static readonly MatrixProperty[] Properties = Declarations.SelectMany(d => new[]
    {
        new MatrixProperty("DateTime", "Sc" + d.Suffix, "default", AttributeArgs: d.Args),
        new MatrixProperty("List<DateTime>", "Li" + d.Suffix, "new()", AttributeArgs: d.Args, Initializer: " = new();"),
        new MatrixProperty("Dictionary<string, DateTime>", "Ma" + d.Suffix, "new()", AttributeArgs: d.Args, Initializer: " = new();"),
    }).Concat(new[]
    {
        new MatrixProperty("IReadOnlyList<DateTime>", "ReadOnlyUtc", "new List<DateTime>()", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc"),
        new MatrixProperty("IEnumerable<DateTime>", "EnumerableUtc", "new List<DateTime>()", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc"),
    }).ToArray();

    private static readonly Lazy<CompiledSample> Sample = new(() => Compile(BuildMatrixSource(Ns, Properties), Ns));

    public static IEnumerable<object[]> Zones() =>
        new[] { "UTC", "America/Chicago", "Asia/Tokyo" }.Select(zone => new object[] { zone });

    private static DateTime ValueOf(string kind) => kind switch
    {
        "Utc" => new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc),
        "Local" => new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local),
        _ => new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Unspecified),
    };

    private static void Set(object entity, string name, object? value) =>
        entity.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!.SetValue(entity, value);

    // ---- Write ------------------------------------------------------------------------------------------------

    /// <summary>
    /// An element and a map value are stored as the scalar property of the same declaration stores the same value:
    /// the declared kind converts the value first and the format is applied.
    /// </summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void ElementAndMapValue_AreWrittenLikeTheScalarWithTheSameDeclaration(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var mismatches = new List<string>();
            foreach (var valueKind in new[] { "Utc", "Local", "Unspecified" })
            {
                foreach (var (suffix, _) in Declarations)
                {
                    var value = ValueOf(valueKind);
                    var entity = sample.CreateEntity();
                    Set(entity, "Sc" + suffix, value);
                    Set(entity, "Li" + suffix, new List<DateTime> { value });
                    Set(entity, "Ma" + suffix, new Dictionary<string, DateTime> { ["k"] = value });
                    var item = sample.ToItem(entity);

                    var scalar = item["m_sc" + suffix.ToLowerInvariant()].S;
                    var element = item["m_li" + suffix.ToLowerInvariant()].L.Single().S;
                    var mapValue = item["m_ma" + suffix.ToLowerInvariant()].M["k"].S;
                    if (element != scalar)
                        mismatches.Add($"{valueKind} value, declared {suffix}: list element '{element}', scalar '{scalar}'");
                    if (mapValue != scalar)
                        mismatches.Add($"{valueKind} value, declared {suffix}: map value '{mapValue}', scalar '{scalar}'");
                }
            }
            mismatches.Should().BeEmpty($"a collection element must be written like a scalar under {zone}");
        });
    }

    /// <summary>The texts that the issue lists for a list declared <c>Utc</c>, by value, in every zone.</summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void ListDeclaredUtc_StoresTheUtcInstantOfAnyKind(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var utc = ValueOf("Utc");
            var local = ValueOf("Local");
            var entity = sample.CreateEntity();
            Set(entity, "LiUtc", new List<DateTime> { utc, local });
            Set(entity, "ReadOnlyUtc", new List<DateTime> { local });
            Set(entity, "EnumerableUtc", new List<DateTime> { local });
            Set(entity, "MaUtc", new Dictionary<string, DateTime> { ["k"] = local });
            var item = sample.ToItem(entity);

            var expectedLocalAsUtc = local.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            item["m_liutc"].L.Select(a => a.S).Should().Equal(new[] { "2025-03-04T09:30:00.1230000Z", expectedLocalAsUtc },
                "a Local element of a list declared Utc is converted to UTC, as a scalar is");
            item["m_readonlyutc"].L.Single().S.Should().Be(expectedLocalAsUtc);
            item["m_enumerableutc"].L.Single().S.Should().Be(expectedLocalAsUtc);
            item["m_mautc"].M["k"].S.Should().Be(expectedLocalAsUtc);
            expectedLocalAsUtc.Should().EndWith("Z");
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public void ListWithFormat_AppliesTheFormatToEveryElement(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var entity = sample.CreateEntity();
            Set(entity, "LiUtcFmt", new List<DateTime> { ValueOf("Utc"), ValueOf("Utc").AddHours(2) });
            Set(entity, "MaUtcFmt", new Dictionary<string, DateTime> { ["k"] = ValueOf("Utc") });
            var item = sample.ToItem(entity);

            item["m_liutcfmt"].L.Select(a => a.S).Should().Equal("2025-03-04 09:30:00", "2025-03-04 11:30:00");
            item["m_mautcfmt"].M["k"].S.Should().Be("2025-03-04 09:30:00");
        });
    }

    // ---- Read -------------------------------------------------------------------------------------------------

    /// <summary>The stored texts of one instant that other writers and older versions produce.</summary>
    private static readonly string[] StoredTexts =
    {
        "2025-03-04T09:30:00.1230000Z",
        "2025-03-04T09:30:00.1230000+01:00",
        "2025-03-04T09:30:00.1230000",
        "2025-03-04T09:30:00.123Z",
        "2025-03-04T09:30:00Z",
        "2025-03-04",
    };

    public static IEnumerable<object[]> ReadCases() =>
        from zone in new[] { "UTC", "America/Chicago", "Asia/Tokyo" }
        from text in StoredTexts
        select new object[] { zone, text };

    /// <summary>
    /// An element and a map value are read as the scalar property of the same declaration reads the same text, in every
    /// zone, by the entity mapper and by the projection mapper.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReadCases))]
    public void ElementAndMapValue_AreReadLikeTheScalarWithTheSameDeclaration(string zone, string text)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var mismatches = new List<string>();
            foreach (var (suffix, _) in Declarations.Where(d => !d.Suffix.EndsWith("Fmt", StringComparison.Ordinal) && d.Suffix != "UtcO"))
            {
                var item = sample.ToItem(sample.CreateEntity());
                var key = suffix.ToLowerInvariant();
                item["m_sc" + key] = new AttributeValue { S = text };
                item["m_li" + key] = new AttributeValue { L = new List<AttributeValue> { new() { S = text } } };
                item["m_ma" + key] = new AttributeValue { M = new Dictionary<string, AttributeValue> { ["k"] = new() { S = text } } };
                foreach (var (label, read) in new[] { ("entity", sample.ReadEntity(item)), ("projection", sample.ReadProjection(item)) })
                {
                    var scalar = Describe(Get(read, "Sc" + suffix));
                    var element = Describe(((List<DateTime>)Get(read, "Li" + suffix)!).Single());
                    var mapValue = Describe(((Dictionary<string, DateTime>)Get(read, "Ma" + suffix)!)["k"]);
                    // A list element with no declared kind keeps the kind of its text (since #299), see UndeclaredListElement_*
                    // and UndeclaredListWithRoundTripFormat_*
                    if (element != scalar && suffix is not ("None" or "NoneO"))
                        mismatches.Add($"{label} declared {suffix}, '{text}': list element {element}, scalar {scalar}");
                    if (mapValue != scalar)
                        mismatches.Add($"{label} declared {suffix}, '{text}': map value {mapValue}, scalar {scalar}");
                }
            }
            mismatches.Should().BeEmpty($"a collection element must be read like a scalar under {zone}");
        });
    }

    /// <summary>
    /// A list element with no declared kind keeps the kind of its text, as it has since #299: a text with <c>Z</c> or an
    /// offset is a UTC instant (<c>Utc</c>), a text without a zone is a clock time (<c>Unspecified</c>). The offset was read
    /// as the local clock of the machine, with <c>Local</c>, and is now the same instant in every zone.
    /// </summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void UndeclaredListElement_KeepsTheKindOfTheTextInEveryZone(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var texts = new (string Text, DateTime Expected)[]
            {
                ("2025-03-04T09:30:00.1230000Z", new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)),
                ("2025-03-04T09:30:00.123Z", new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)),
                ("2025-03-04T09:30:00Z", new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc)),
                ("2025-03-04T09:30:00.1230000+01:00", new DateTime(2025, 3, 4, 8, 30, 0, 123, DateTimeKind.Utc)),
                ("2025-03-04T09:30:00.1230000", new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Unspecified)),
                ("2025-03-04", new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Unspecified)),
            };
            var item = sample.ToItem(sample.CreateEntity());
            item["m_linone"] = new AttributeValue { L = texts.Select(t => new AttributeValue { S = t.Text }).ToList() };
            foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
            {
                var list = (List<DateTime>)Get(read, "LiNone")!;
                list.Select(d => Describe(d)).Should().Equal(texts.Select(t => Describe(t.Expected)).ToArray());
            }
        });
    }

    /// <summary>
    /// A list with no declared kind and <c>Format = "o"</c> reads like the same list without a <c>Format</c> (issue #381): the
    /// round-trip format does not change what an element reads, in the entity, projection and stream mappers. A map value
    /// reads like the map without a <c>Format</c>, and a scalar like the scalar without a <c>Format</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReadCases))]
    public void UndeclaredListWithRoundTripFormat_ReadsLikeTheListWithoutAFormat(string zone, string text)
    {
        var sample = Sample.Value;
        _ = StreamCompiled.Value.RequireAssembly();
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            foreach (var key in new[] { "none", "noneo" })
            {
                item["m_sc" + key] = new AttributeValue { S = text };
                item["m_li" + key] = new AttributeValue { L = new List<AttributeValue> { new() { S = text } } };
                item["m_ma" + key] = new AttributeValue { M = new Dictionary<string, AttributeValue> { ["k"] = new() { S = text } } };
            }
            foreach (var (label, read) in new[] { ("entity", sample.ReadEntity(item)), ("projection", sample.ReadProjection(item)) })
            {
                Describe(((List<DateTime>)Get(read, "LiNoneO")!).Single()).Should().Be(
                    Describe(((List<DateTime>)Get(read, "LiNone")!).Single()), $"{label}, '{text}' in {zone}");
                Describe(((Dictionary<string, DateTime>)Get(read, "MaNoneO")!)["k"]).Should().Be(
                    Describe(((Dictionary<string, DateTime>)Get(read, "MaNone")!)["k"]), $"{label}, '{text}' in {zone}");
                Describe(Get(read, "ScNoneO")).Should().Be(Describe(Get(read, "ScNone")), $"{label}, '{text}' in {zone}");
            }
            var streamImage = ListImage(text);
            var streamList = (List<DateTime>)Get(StreamTestRunner.ReadStream(StreamType(5), streamImage)!, "V")!;
            var plainList = (List<DateTime>)Get(StreamTestRunner.ReadStream(StreamType(2), streamImage)!, "V")!;
            Describe(streamList.Single()).Should().Be(Describe(plainList.Single()), $"stream, '{text}' in {zone}");
        });
    }

    /// <summary>
    /// A list or map declared <c>Utc</c> returns the same UTC instant in every zone: the text with an offset is converted to
    /// UTC and the kind is <c>Utc</c>. Before, the offset text was read as the local clock of the machine, and a map value
    /// was labelled <c>Unspecified</c>.
    /// </summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void DeclaredUtc_ReadsTheSameInstantInEveryZone(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item["m_liutc"] = new AttributeValue
            {
                L = new List<AttributeValue>
                {
                    new() { S = "2025-03-04T09:30:00.1230000Z" },
                    new() { S = "2025-03-04T09:30:00.1230000+01:00" },
                    new() { S = "2025-03-04T09:30:00.1230000" },
                }
            };
            item["m_mautc"] = new AttributeValue
            {
                M = new Dictionary<string, AttributeValue>
                {
                    ["z"] = new() { S = "2025-03-04T09:30:00.1230000Z" },
                    ["off"] = new() { S = "2025-03-04T09:30:00.1230000+01:00" },
                    ["none"] = new() { S = "2025-03-04T09:30:00.1230000" },
                }
            };
            foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
            {
                var list = (List<DateTime>)Get(read, "LiUtc")!;
                list.Select(d => Describe(d)).Should().Equal(
                    Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)),
                    Describe(new DateTime(2025, 3, 4, 8, 30, 0, 123, DateTimeKind.Utc)),
                    Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)));

                var map = (Dictionary<string, DateTime>)Get(read, "MaUtc")!;
                Describe(map["z"]).Should().Be(Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)));
                Describe(map["off"]).Should().Be(Describe(new DateTime(2025, 3, 4, 8, 30, 0, 123, DateTimeKind.Utc)));
                Describe(map["none"]).Should().Be(Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc)));
            }
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public void DeclaredLocal_ReadsAnInstantAsLocalTimeAndAClockAsLocal(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item["m_lilocal"] = new AttributeValue
            {
                L = new List<AttributeValue>
                {
                    new() { S = "2025-03-04T09:30:00.1230000Z" },
                    new() { S = "2025-03-04T09:30:00.1230000" },
                }
            };
            var utcInstant = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
            var list = (List<DateTime>)Get(sample.ReadEntity(item), "LiLocal")!;
            Describe(list[0]).Should().Be(Describe(utcInstant.ToLocalTime()), "text with Z is an instant: it becomes local time");
            Describe(list[1]).Should().Be(Describe(new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local)), "text without a zone is a local clock");
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public void ListWithFormat_ReadsTheFormattedText(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item["m_liutcfmt"] = new AttributeValue { L = new List<AttributeValue> { new() { S = "2025-03-04 09:30:00" } } };
            item["m_mautcfmt"] = new AttributeValue { M = new Dictionary<string, AttributeValue> { ["k"] = new() { S = "2025-03-04 09:30:00" } } };
            var expected = Describe(new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc));
            foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
            {
                Describe(((List<DateTime>)Get(read, "LiUtcFmt")!).Single()).Should().Be(expected);
                Describe(((Dictionary<string, DateTime>)Get(read, "MaUtcFmt")!)["k"]).Should().Be(expected);
            }
        });
    }

    /// <summary>What the collections wrote before and after: a value written by the mapper reads back the same instant.</summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void DeclaredKind_RoundTripsEveryKindOfValueAsTheSameInstant(string zone)
    {
        var sample = Sample.Value;
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            foreach (var valueKind in new[] { "Utc", "Local" })
            {
                var value = ValueOf(valueKind);
                var entity = sample.CreateEntity();
                Set(entity, "LiUtc", new List<DateTime> { value });
                Set(entity, "LiLocal", new List<DateTime> { value });
                Set(entity, "MaUtc", new Dictionary<string, DateTime> { ["k"] = value });
                var item = sample.ToItem(entity);
                foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
                {
                    var utcList = ((List<DateTime>)Get(read, "LiUtc")!).Single();
                    var localList = ((List<DateTime>)Get(read, "LiLocal")!).Single();
                    var utcMap = ((Dictionary<string, DateTime>)Get(read, "MaUtc")!)["k"];
                    utcList.Kind.Should().Be(DateTimeKind.Utc);
                    utcList.Ticks.Should().Be(value.ToUniversalTime().Ticks, $"{valueKind} value in {zone}");
                    utcMap.Kind.Should().Be(DateTimeKind.Utc);
                    utcMap.Ticks.Should().Be(value.ToUniversalTime().Ticks);
                    localList.Kind.Should().Be(DateTimeKind.Local);
                    localList.ToUniversalTime().Ticks.Should().Be(value.ToUniversalTime().Ticks);
                }
            }
        });
    }

    // ---- Stream mapper (issue #292, #386 added the list and dictionary reads) -------------------------------------------

    private static readonly IReadOnlyList<StreamCase> StreamCases = new[]
    {
        new StreamCase("List Utc", "List<DateTime>", "new()", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc", Initializer: " = new();"),
        new StreamCase("List Local", "List<DateTime>", "new()", AttributeArgs: ", DateTimeKind = DateTimeKind.Local", Initializer: " = new();"),
        new StreamCase("List none", "List<DateTime>", "new()", Initializer: " = new();"),
        new StreamCase("List Utc format", "List<DateTime>", "new()", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"yyyy-MM-dd HH:mm:ss\"", Initializer: " = new();"),
        new StreamCase("Map Utc", "Dictionary<string, DateTime>", "new()", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc", Initializer: " = new();"),
        new StreamCase("List none o", "List<DateTime>", "new()", AttributeArgs: ", Format = \"o\"", Initializer: " = new();"),
    };

    private static readonly Lazy<StreamCompilation> StreamCompiled = new(() =>
        StreamCompilation.Compile(StreamCompilation.BuildSource(Ns + "S", StreamCases)));

    private static Type StreamType(int index) => StreamTestRunner.TypeOf(StreamCompiled.Value.RequireAssembly(), Ns + "S", StreamCompilation.ClassName(index));

    private static Dictionary<string, DynamoDBEvent.AttributeValue> ListImage(params string[] texts) => new()
    {
        ["pk"] = new() { S = "p" },
        ["v"] = new() { L = texts.Select(t => new DynamoDBEvent.AttributeValue { S = t }).ToList() },
    };

    /// <summary>
    /// The stream mapper reads a list as the entity mapper reads the same stored item: the declared kind and format are
    /// applied to each element (issue #386 added the stream read of lists and dictionaries of dates).
    /// </summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void StreamMapper_ReadsAListLikeTheEntityMapper(string zone)
    {
        _ = StreamCompiled.Value.RequireAssembly();
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var mismatches = new List<string>();
            for (var index = 0; index < 3; index++)
            {
                var type = StreamType(index);
                var texts = new[] { "2025-03-04T09:30:00.1230000Z", "2025-03-04T09:30:00.1230000+01:00", "2025-03-04T09:30:00.1230000" };
                var image = ListImage(texts);
                var fromStream = (IEnumerable<DateTime>)Get(StreamTestRunner.ReadStream(type, image)!, "V")!;
                var item = new Dictionary<string, SdkAttributeValue>
                {
                    ["pk"] = new() { S = "p" },
                    ["v"] = new() { L = texts.Select(t => new SdkAttributeValue { S = t }).ToList() },
                };
                var fromEntity = (IEnumerable<DateTime>)Get(StreamTestRunner.ReadEntity(type, item), "V")!;
                if (Describe(fromStream) != Describe(fromEntity))
                    mismatches.Add($"{StreamCases[index].Name}: stream {Describe(fromStream)}, entity {Describe(fromEntity)}");
            }
            mismatches.Should().BeEmpty($"the stream mapper and the entity mapper must agree under {zone}");

            var utcList = (List<DateTime>)Get(StreamTestRunner.ReadStream(StreamType(0), ListImage("2025-03-04T09:30:00.1230000+01:00"))!, "V")!;
            Describe(utcList.Single()).Should().Be(Describe(new DateTime(2025, 3, 4, 8, 30, 0, 123, DateTimeKind.Utc)),
                "an offset text read into a list declared Utc is the UTC instant with Kind Utc in every zone");
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public void StreamMapper_AppliesTheFormatOfAListProperty(string zone)
    {
        _ = StreamCompiled.Value.RequireAssembly();
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var list = (List<DateTime>)Get(StreamTestRunner.ReadStream(StreamType(3), ListImage("2025-03-04 09:30:00"))!, "V")!;
            Describe(list.Single()).Should().Be(Describe(new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc)));
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public void StreamMapper_ReadsADictionaryOfDatesWithTheDeclaredKind(string zone)
    {
        _ = StreamCompiled.Value.RequireAssembly();
        DateTimeKindFormatRoundTripTests.WithTimeZone(zone, () =>
        {
            var type = StreamType(4);
            var image = new Dictionary<string, DynamoDBEvent.AttributeValue>
            {
                ["pk"] = new() { S = "p" },
                ["v"] = new()
                {
                    M = new Dictionary<string, DynamoDBEvent.AttributeValue>
                    {
                        ["off"] = new() { S = "2025-03-04T09:30:00.1230000+01:00" },
                    }
                },
            };
            var method = type.GetMethod("FromDynamoDbStream", new[] { typeof(Dictionary<string, DynamoDBEvent.AttributeValue>), typeof(FluentDynamoDbOptions) })!;
            var entity = StreamTestRunner.Invoke(method, image, null)!;
            var map = (Dictionary<string, DateTime>)Get(entity, "V")!;
            Describe(map["off"]).Should().Be(Describe(new DateTime(2025, 3, 4, 8, 30, 0, 123, DateTimeKind.Utc)));
        });
    }
}
