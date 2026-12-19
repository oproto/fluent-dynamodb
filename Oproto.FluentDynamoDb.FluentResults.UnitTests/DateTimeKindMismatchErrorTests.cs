using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Utility;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

/// <summary>
/// GitHub issue #330, PR 4: the exception of <c>DateTimeEnforcement.Strict</c> for a <c>DateTime</c> with the wrong <c>Kind</c> is a
/// <see cref="DynamoDbMappingException"/>, so the result API reports it as a <see cref="MappingError"/> that names the entity and the
/// property, and its text holds no value.
/// </summary>
public class DateTimeKindMismatchErrorTests
{
    private sealed class Order;

    [Fact]
    public void TheGuardException_BecomesAMappingErrorThatNamesTheEntityAndTheProperty()
    {
        var value = new DateTime(1987, 6, 5, 4, 3, 2, 987, DateTimeKind.Local);
        var thrown = Assert.Throws<DynamoDbMappingException>(() => DateTimeKindGuard.Require(value, DateTimeKind.Utc, typeof(Order), "CreatedAt"));
        var error = DynamoDbErrors.FromException(thrown);
        var mapping = error.Should().BeOfType<MappingError>().Subject;
        mapping.Message.Should().Contain("Property 'CreatedAt' of Order is declared DateTimeKind.Utc but the value has Kind Local");
        mapping.FieldName.Should().Be("CreatedAt");
        mapping.EntityType.Should().Be(typeof(Order).FullName);
        mapping.ToString().Should().NotContain("1987");
        mapping.Message.Should().NotContain("1987");
    }
}
