using System.Reflection;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Encryption.Kms.UnitTests.BlindIndex;

/// <summary>The public API of the KMS blind index profile: the types, their constructors and the interface.</summary>
[Trait("Category", "Unit")]
[Trait("Feature", "BlindIndex")]
public class KmsBlindIndexPublicApiTests
{
    private static readonly Assembly KmsAssembly = typeof(KmsBlindIndexHasher).Assembly;

    [Fact]
    public void TheBlindIndexTypes_ArePublic_AndTheNewPublicSurface_IsExactlyThese()
    {
        var expected = new[]
        {
            nameof(IKmsBlindIndexKeyResolver), nameof(KmsBlindIndexHasher), nameof(KmsKeyPerTenantResolver), nameof(KmsKeyPerVersionResolver)
        };

#pragma warning disable IL2026 // a test that lists the exported types of the assembly under test; it is never trimmed
        var actual = KmsAssembly.ExportedTypes
            .Where(t => t.Name.Contains("BlindIndex", StringComparison.Ordinal) || t.Name.StartsWith("KmsKeyPer", StringComparison.Ordinal))
            .Select(t => t.Name);
#pragma warning restore IL2026

        actual.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void TheHasherAndTheResolvers_AreSealed_AndImplementTheirInterfaces()
    {
        typeof(KmsBlindIndexHasher).IsSealed.Should().BeTrue();
        typeof(KmsKeyPerVersionResolver).IsSealed.Should().BeTrue();
        typeof(KmsKeyPerTenantResolver).IsSealed.Should().BeTrue();
        typeof(KmsBlindIndexHasher).Should().Implement<IBlindIndexHasher>();
        typeof(KmsKeyPerVersionResolver).Should().Implement<IKmsBlindIndexKeyResolver>();
        typeof(KmsKeyPerTenantResolver).Should().Implement<IKmsBlindIndexKeyResolver>();
    }

    [Fact]
    public void TheResolverInterface_HasOneMember_ResolveKeyIdAsync()
    {
        var members = typeof(IKmsBlindIndexKeyResolver).GetMembers();

        var method = members.Should().ContainSingle().Which.Should().BeAssignableTo<MethodInfo>().Subject;
        method.Name.Should().Be("ResolveKeyIdAsync");
        method.ReturnType.Should().Be(typeof(Task<string>));
        var parameters = method.GetParameters();
        parameters.Select(p => p.ParameterType).Should().Equal(typeof(int), typeof(string), typeof(CancellationToken));
        parameters.Select(p => p.Name).Should().Equal("keyVersion", "effectiveContextId", "cancellationToken");
        parameters[2].HasDefaultValue.Should().BeTrue();
    }

    [Fact]
    public void TheHasherConstructor_IsTheOneOfTheSpecification()
    {
        var constructor = typeof(KmsBlindIndexHasher).GetConstructors().Should().ContainSingle().Subject;

        var parameters = constructor.GetParameters();
        parameters.Select(p => p.Name).Should().Equal("kms", "keyResolver", "keyVersions", "requireContextId");
        parameters.Select(p => p.ParameterType).Should().Equal(
            typeof(Amazon.KeyManagementService.IAmazonKeyManagementService), typeof(IKmsBlindIndexKeyResolver),
            typeof(IReadOnlyList<int>), typeof(bool));
        parameters[3].HasDefaultValue.Should().BeTrue();
        parameters[3].DefaultValue.Should().Be(false);
    }

    [Fact]
    public void TheResolverConstructors_AreTheOnesOfTheSpecification()
    {
        var perVersion = typeof(KmsKeyPerVersionResolver).GetConstructors().Should().ContainSingle().Subject.GetParameters();
        perVersion.Select(p => p.Name).Should().Equal("keyIdByVersion");
        perVersion[0].ParameterType.Should().Be(typeof(IReadOnlyDictionary<int, string>));

        var perTenant = typeof(KmsKeyPerTenantResolver).GetConstructors().Should().ContainSingle().Subject.GetParameters();
        perTenant.Select(p => p.Name).Should().Equal("keyIdFor", "fallbackByVersion");
        perTenant[0].ParameterType.Should().Be(typeof(Func<int, string?, string?>));
        perTenant[1].ParameterType.Should().Be(typeof(IReadOnlyDictionary<int, string>));
        perTenant[1].HasDefaultValue.Should().BeTrue();
    }

    [Fact]
    public void ThePublicMembersOfTheHasher_AreTheInterface_AndNothingElse()
    {
        var members = typeof(KmsBlindIndexHasher)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m is not ConstructorInfo)
            .Select(m => m.Name);

        members.Should().BeEquivalentTo("KeyVersions", "get_KeyVersions", "ComputeMacAsync");
    }
}
