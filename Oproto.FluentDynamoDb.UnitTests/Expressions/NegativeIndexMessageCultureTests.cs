using System.Globalization;
using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Utility;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// Issue #395: the text that the library writes in the message of a rejected negative index
/// (<c>List index must be non-negative. Got: -1</c>) writes the number with the invariant culture. sv-SE writes U+2212 as
/// the negative sign, so that text read "Got: −1" before. The BCL appends its own "Actual value was ..." line to an
/// <see cref="ArgumentOutOfRangeException"/> that carries an actual value, in the current culture; the tests assert the
/// text that the library writes (the start of the message), not that line.
/// </summary>
public class NegativeIndexMessageCultureTests
{
    public class TaggedItem
    {
        [DynamoDbAttribute("tags")]
        public List<string> Tags { get; set; } = new();
    }

    public class TaggedUpdateExpressions
    {
        public UpdateExpressionProperty<List<string>> Tags { get; } = new();
    }
    public class TaggedUpdateModel
    {
        public List<string>? Tags { get; set; }
    }
    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "sv-SE", "fr-FR" }.Select(c => new object[] { c });

    private static void WithCulture(string name, Action action)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NegativeListIndexInFilter_OwnMessageTextHasAsciiMinus(string culture)
    {
        WithCulture(culture, () =>
        {
            var context = new ExpressionContext(
                new AttributeValueInternal(), new AttributeNameInternal(), null, ExpressionValidationMode.None);
            int index = -1;
            Expression<Func<TaggedItem, bool>> expression = x => x.Tags[index] == "featured";

            var action = () => new ExpressionTranslator().Translate(expression, context);

            action.Should().Throw<ArgumentOutOfRangeException>()
                .Which.Message.Should().StartWith("List index must be non-negative. Got: -1 ");
        });
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public void NegativeListIndexInUpdate_OwnMessageTextHasAsciiMinus(string culture)
    {
        WithCulture(culture, () =>
        {
            var context = new ExpressionContext(
                new AttributeValueInternal(), new AttributeNameInternal(), null, ExpressionValidationMode.None);
            int index = -1;
            Expression<Func<TaggedUpdateExpressions, TaggedUpdateModel>> expression =
                x => new TaggedUpdateModel { Tags = x.Tags.SetAt(index, "featured") };
            var translator = new UpdateExpressionTranslator(
                logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);
            var action = () => translator.TranslateUpdateExpression(expression, context);
            action.Should().Throw<ArgumentOutOfRangeException>()
                .Which.Message.Should().StartWith("List index must be non-negative. Got: -1 ");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NegativeParameterIndexInFormatString_MessageHasAsciiMinus(string culture)
    {
        WithCulture(culture, () =>
        {
            var action = () => FormatStringProcessor.ProcessFormatString(
                "#status = {-1}", new object[] { "ACTIVE" }, new AttributeValueInternal());

            action.Should().Throw<FormatException>()
                .Which.Message.Should().Contain("invalid parameter indices: -1.");
        });
    }
}
