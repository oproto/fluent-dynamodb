using AwesomeAssertions;
using Oproto.FluentDynamoDb.Streams.Extensions;
using Oproto.FluentDynamoDb.Streams.Processing;
using LambdaAttributeValue = Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue;

namespace Oproto.FluentDynamoDb.Streams.UnitTests.Processing;

public class DiscriminatorStreamProcessorBuilderTests
{
    // Test entities with generated stream conversion methods
    public class UserEntity
    {
        public string PK { get; set; } = string.Empty;
        public string SK { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;

        public static UserEntity? FromDynamoDbStream(Dictionary<string, LambdaAttributeValue>? item)
        {
            if (item == null) return null;

            return new UserEntity
            {
                PK = item.TryGetValue("PK", out var pk) ? pk.S : string.Empty,
                SK = item.TryGetValue("SK", out var sk) ? sk.S : string.Empty,
                Name = item.TryGetValue("Name", out var name) ? name.S : string.Empty,
                EntityType = item.TryGetValue("EntityType", out var type) ? type.S : string.Empty
            };
        }

        public static UserEntity? FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage)
        {
            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;
            return FromDynamoDbStream(image);
        }
    }

    public class OrderEntity
    {
        public string PK { get; set; } = string.Empty;
        public string SK { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public string EntityType { get; set; } = string.Empty;

        public static OrderEntity? FromDynamoDbStream(Dictionary<string, LambdaAttributeValue>? item)
        {
            if (item == null) return null;

            return new OrderEntity
            {
                PK = item.TryGetValue("PK", out var pk) ? pk.S : string.Empty,
                SK = item.TryGetValue("SK", out var sk) ? sk.S : string.Empty,
                Total = item.TryGetValue("Total", out var total) ? decimal.Parse(total.N) : 0,
                EntityType = item.TryGetValue("EntityType", out var type) ? type.S : string.Empty
            };
        }

        public static OrderEntity? FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage)
        {
            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;
            return FromDynamoDbStream(image);
        }
    }

    public class ProductEntity
    {
        public string PK { get; set; } = string.Empty;
        public string SK { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;

        public static ProductEntity? FromDynamoDbStream(Dictionary<string, LambdaAttributeValue>? item)
        {
            if (item == null) return null;

            return new ProductEntity
            {
                PK = item.TryGetValue("PK", out var pk) ? pk.S : string.Empty,
                SK = item.TryGetValue("SK", out var sk) ? sk.S : string.Empty,
                ProductName = item.TryGetValue("ProductName", out var name) ? name.S : string.Empty
            };
        }

        public static ProductEntity? FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage)
        {
            var image = useNewImage ? streamRecord.NewImage : streamRecord.OldImage;
            return FromDynamoDbStream(image);
        }
    }

    private DynamoDBEvent.DynamodbStreamRecord CreateStreamRecord(
        string eventName,
        Dictionary<string, LambdaAttributeValue>? newImage = null,
        Dictionary<string, LambdaAttributeValue>? oldImage = null,
        Dictionary<string, LambdaAttributeValue>? keys = null)
    {
        return new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = eventName,
            Dynamodb = new DynamoDBEvent.StreamRecord
            {
                NewImage = newImage,
                OldImage = oldImage,
                Keys = keys ?? new Dictionary<string, LambdaAttributeValue>()
            }
        };
    }

    private Dictionary<string, LambdaAttributeValue> CreateUserImage(
        string pk = "USER#123",
        string sk = "PROFILE",
        string name = "John Doe",
        string entityType = "User")
    {
        return new Dictionary<string, LambdaAttributeValue>
        {
            ["PK"] = new LambdaAttributeValue { S = pk },
            ["SK"] = new LambdaAttributeValue { S = sk },
            ["Name"] = new LambdaAttributeValue { S = name },
            ["EntityType"] = new LambdaAttributeValue { S = entityType }
        };
    }

    private Dictionary<string, LambdaAttributeValue> CreateOrderImage(
        string pk = "USER#123",
        string sk = "ORDER#456",
        decimal total = 99.99m,
        string entityType = "Order")
    {
        return new Dictionary<string, LambdaAttributeValue>
        {
            ["PK"] = new LambdaAttributeValue { S = pk },
            ["SK"] = new LambdaAttributeValue { S = sk },
            ["Total"] = new LambdaAttributeValue { N = total.ToString() },
            ["EntityType"] = new LambdaAttributeValue { S = entityType }
        };
    }

    private Dictionary<string, LambdaAttributeValue> CreateProductImage(
        string pk = "PRODUCT#789",
        string sk = "METADATA",
        string productName = "Widget")
    {
        return new Dictionary<string, LambdaAttributeValue>
        {
            ["PK"] = new LambdaAttributeValue { S = pk },
            ["SK"] = new LambdaAttributeValue { S = sk },
            ["ProductName"] = new LambdaAttributeValue { S = productName }
        };
    }

    [Fact]
    public async Task ProcessAsync_ExactDiscriminatorMatch_ExecutesCorrectHandler()
    {
        // Arrange
        var newImage = CreateUserImage(entityType: "User");
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var userHandlerExecuted = false;
        var orderHandlerExecuted = false;

        // Act
        await record.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .OnInsert(async (_, user) =>
                {
                    userHandlerExecuted = true;
                    user.Name.Should().Be("John Doe");
                    await Task.CompletedTask;
                })
            .For<OrderEntity>("Order")
                .OnInsert(async (_, order) =>
                {
                    orderHandlerExecuted = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        userHandlerExecuted.Should().BeTrue();
        orderHandlerExecuted.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessAsync_PrefixPatternMatch_ExecutesCorrectHandler()
    {
        // Arrange
        var newImage = CreateUserImage(sk: "USER#123");
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var userHandlerExecuted = false;
        UserEntity? capturedUser = null;

        // Act
        await record.Process()
            .WithDiscriminator("SK")
            .For<UserEntity>("USER#*")
                .OnInsert(async (_, user) =>
                {
                    userHandlerExecuted = true;
                    capturedUser = user;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        userHandlerExecuted.Should().BeTrue();
        capturedUser.Should().NotBeNull();
        capturedUser!.SK.Should().Be("USER#123");
    }

    [Fact]
    public async Task ProcessAsync_SuffixPatternMatch_ExecutesCorrectHandler()
    {
        // Arrange
        var newImage = CreateOrderImage(sk: "ADMIN#ORDER");
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var orderHandlerExecuted = false;
        OrderEntity? capturedOrder = null;

        // Act
        await record.Process()
            .WithDiscriminator("SK")
            .For<OrderEntity>("*#ORDER")
                .OnInsert(async (_, order) =>
                {
                    orderHandlerExecuted = true;
                    capturedOrder = order;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        orderHandlerExecuted.Should().BeTrue();
        capturedOrder.Should().NotBeNull();
        capturedOrder!.SK.Should().Be("ADMIN#ORDER");
    }

    [Fact]
    public async Task ProcessAsync_ContainsPatternMatch_ExecutesCorrectHandler()
    {
        // Arrange
        var newImage = CreateUserImage(sk: "ADMIN#USER#123");
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var userHandlerExecuted = false;
        UserEntity? capturedUser = null;

        // Act
        await record.Process()
            .WithDiscriminator("SK")
            .For<UserEntity>("*#USER#*")
                .OnInsert(async (_, user) =>
                {
                    userHandlerExecuted = true;
                    capturedUser = user;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        userHandlerExecuted.Should().BeTrue();
        capturedUser.Should().NotBeNull();
        capturedUser!.SK.Should().Be("ADMIN#USER#123");
    }

    // A pattern with a wildcard inside, such as the discriminator pattern "INVOICE#*#LINE#*" of a composite sort key, matches
    // as the generated stream mapper and MatchesEntity read it: the literal parts appear in the order of the pattern and do not
    // overlap, the first part is a prefix unless the pattern starts with a wildcard, and the last part is a suffix unless the
    // pattern ends with a wildcard. A wildcard may be empty, except that a part which is also written inside the first part
    // ("A*A") has text on both sides (docs/reference/DiscriminatorPatternMatching.md).
    [Theory]
    [InlineData("INVOICE#*#LINE#*", "INVOICE#INV-1#LINE#2", true)]
    [InlineData("INVOICE#*#LINE#*", "INVOICE#INV-1#LINE#", true)]
    [InlineData("INVOICE#*#LINE#*", "ORDER#INV-1#LINE#2", false)]
    [InlineData("INVOICE#*#LINE#*", "INVOICE#INV-1", false)]
    [InlineData("INVOICE#*#LINE", "INVOICE#INV-1#LINE", true)]
    [InlineData("INVOICE#*#LINE", "INVOICE#INV-1#LINE#2", false)]
    [InlineData("A*B*C*", "AxBxC", true)]
    [InlineData("A*B*C*", "BxC", false)]
    [InlineData("INVOICE#*#LINE#*", "INVOICE##LINE#1", true)]
    [InlineData("INVOICE#*#LINE#*", "INVOICE#LINE#1", false)]
    [InlineData("INVOICE#*#LINE#*", "INVOICE#A#LINE#B#LINE#C", true)]
    [InlineData("*#A#*#B#*", "X#A#Y#B#Z", true)]
    [InlineData("*#A#*#B#*", "#A#B#", false)]
    [InlineData("*#A#*#B#*", "X#B#Y#A#Z", false)]
    [InlineData("A#*#B", "A#X#B", true)]
    [InlineData("A#*#B", "A#B", false)]
    [InlineData("A*A", "AA", false)]
    [InlineData("A*A", "A", false)]
    [InlineData("A*B*C*", "ACB", false)]
    public async Task ProcessAsync_PatternWithAnInnerWildcard_MatchesLikeTheStreamMapper(string pattern, string sk, bool expected)
    {
        // Arrange
        var record = CreateStreamRecord("INSERT", newImage: CreateUserImage(sk: sk));
        var handled = false;
        // Act
        await record.Process()
            .WithDiscriminator("SK")
            .For<UserEntity>(pattern)
                .OnInsert(async (_, _) =>
                {
                    handled = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();
        // Assert
        handled.Should().Be(expected, $"the pattern '{pattern}' {(expected ? "matches" : "does not match")} '{sk}'");
    }

    // The discriminator is stored key text, so a pattern is compared ordinally. A culture-sensitive comparison skips ignorable
    // characters (a soft hyphen, a zero-width space), reads a combining sequence as its composed letter and, in cs-CZ, "ch" as one letter.
    [Theory]
    [InlineData("tr-TR", "ORDER#*", "ORDER#1", true)]
    [InlineData("tr-TR", "ORDER#*", "\u00ADORDER#1", false)]
    [InlineData("tr-TR", "*#LINE", "X#LINE\u00AD", false)]
    [InlineData("tr-TR", "\u00E4#*", "a\u0308#1", false)]
    [InlineData("tr-TR", "\u00E4#*", "\u00E4#1", true)]
    [InlineData("tr-TR", "INVOICE#*#LINE#*", "\u00ADINVOICE#1#LINE#2", false)]
    [InlineData("cs-CZ", "c*", "ch1", true)]
    [InlineData("cs-CZ", "*#c", "x#c", true)]
    [InlineData("cs-CZ", "ORDER#*", "\u200BORDER#1", false)]
    [InlineData("en-US", "ORDER#*", "ORDER\u200B#1", false)]
    public async Task ProcessAsync_ComparesThePatternOrdinally(string culture, string pattern, string sk, bool expected)
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            var record = CreateStreamRecord("INSERT", newImage: CreateUserImage(sk: sk));
            var handled = false;

            await record.Process()
                .WithDiscriminator("SK")
                .For<UserEntity>(pattern)
                    .OnInsert((_, _) =>
                    {
                        handled = true;
                        return Task.CompletedTask;
                    })
                .ProcessAsync();

            handled.Should().Be(expected, $"under {culture} the pattern '{pattern}' {(expected ? "matches" : "does not match")} '{sk}' as plain characters");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public async Task ProcessAsync_UnknownDiscriminatorValue_ExecutesOnUnknownTypeHandler()
    {
        // Arrange
        var newImage = CreateProductImage();
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var unknownTypeHandlerExecuted = false;
        DynamoDBEvent.DynamodbStreamRecord? capturedRecord = null;

        // Act
        await record.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .OnInsert(async (_, user) => await Task.CompletedTask)
            .For<OrderEntity>("Order")
                .OnInsert(async (_, order) => await Task.CompletedTask)
            .OnUnknownType(async r =>
            {
                unknownTypeHandlerExecuted = true;
                capturedRecord = r;
                await Task.CompletedTask;
            })
            .ProcessAsync();

        // Assert
        unknownTypeHandlerExecuted.Should().BeTrue();
        capturedRecord.Should().NotBeNull();
    }

    [Fact]
    public async Task ProcessAsync_UnknownDiscriminatorValueWithoutHandler_SkipsSilently()
    {
        // Arrange
        var newImage = CreateProductImage();
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var userHandlerExecuted = false;

        // Act & Assert - should not throw
        await record.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .OnInsert(async (_, user) =>
                {
                    userHandlerExecuted = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        userHandlerExecuted.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessAsync_MissingDiscriminatorField_ExecutesOnUnknownTypeHandler()
    {
        // Arrange
        var newImage = new Dictionary<string, LambdaAttributeValue>
        {
            ["PK"] = new LambdaAttributeValue { S = "TEST#123" },
            ["SK"] = new LambdaAttributeValue { S = "METADATA" }
            // EntityType field is missing
        };
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var unknownTypeHandlerExecuted = false;

        // Act
        await record.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .OnInsert(async (_, user) => await Task.CompletedTask)
            .OnUnknownType(async r =>
            {
                unknownTypeHandlerExecuted = true;
                await Task.CompletedTask;
            })
            .ProcessAsync();

        // Assert
        unknownTypeHandlerExecuted.Should().BeTrue();
    }

    [Fact]
    public async Task ProcessAsync_DiscriminatorFromNewImage_InsertEvent()
    {
        // Arrange
        var newImage = CreateUserImage(entityType: "User");
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var handlerExecuted = false;

        // Act
        await record.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .OnInsert(async (_, user) =>
                {
                    handlerExecuted = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        handlerExecuted.Should().BeTrue();
    }

    [Fact]
    public async Task ProcessAsync_DiscriminatorFromOldImage_RemoveEvent()
    {
        // Arrange
        var oldImage = CreateUserImage(entityType: "User");
        var record = CreateStreamRecord("REMOVE", oldImage: oldImage);

        var handlerExecuted = false;

        // Act
        await record.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .OnDelete(async (user, _) =>
                {
                    handlerExecuted = true;
                    user.Name.Should().Be("John Doe");
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        handlerExecuted.Should().BeTrue();
    }

    [Fact]
    public async Task ProcessAsync_FirstMatchWins_MultiplePatterns()
    {
        // Arrange
        var newImage = CreateUserImage(sk: "USER#123");
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var firstHandlerExecuted = false;
        var secondHandlerExecuted = false;

        // Act
        await record.Process()
            .WithDiscriminator("SK")
            .For<UserEntity>("USER#*")  // This should match first
                .OnInsert(async (_, user) =>
                {
                    firstHandlerExecuted = true;
                    await Task.CompletedTask;
                })
            .For<UserEntity>("*#123")  // This would also match but should not execute
                .OnInsert(async (_, user) =>
                {
                    secondHandlerExecuted = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        firstHandlerExecuted.Should().BeTrue();
        secondHandlerExecuted.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessAsync_MultipleEntityTypes_RoutesCorrectly()
    {
        // Arrange - User record
        var userImage = CreateUserImage(entityType: "User");
        var userRecord = CreateStreamRecord("INSERT", newImage: userImage);

        // Arrange - Order record
        var orderImage = CreateOrderImage(entityType: "Order");
        var orderRecord = CreateStreamRecord("INSERT", newImage: orderImage);

        var userHandlerExecuted = false;
        var orderHandlerExecuted = false;

        // Act - Process user record
        await userRecord.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .OnInsert(async (_, user) =>
                {
                    userHandlerExecuted = true;
                    await Task.CompletedTask;
                })
            .For<OrderEntity>("Order")
                .OnInsert(async (_, order) =>
                {
                    orderHandlerExecuted = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert - Only user handler executed
        userHandlerExecuted.Should().BeTrue();
        orderHandlerExecuted.Should().BeFalse();

        // Reset
        userHandlerExecuted = false;
        orderHandlerExecuted = false;

        // Act - Process order record
        await orderRecord.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .OnInsert(async (_, user) =>
                {
                    userHandlerExecuted = true;
                    await Task.CompletedTask;
                })
            .For<OrderEntity>("Order")
                .OnInsert(async (_, order) =>
                {
                    orderHandlerExecuted = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert - Only order handler executed
        userHandlerExecuted.Should().BeFalse();
        orderHandlerExecuted.Should().BeTrue();
    }

    [Fact]
    public void For_WithNullPattern_ThrowsArgumentException()
    {
        // Arrange
        var record = CreateStreamRecord("INSERT");

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
        {
            record.Process()
                .WithDiscriminator("EntityType")
                .For<UserEntity>(null!);
        });
    }

    [Fact]
    public void For_WithEmptyPattern_ThrowsArgumentException()
    {
        // Arrange
        var record = CreateStreamRecord("INSERT");

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
        {
            record.Process()
                .WithDiscriminator("EntityType")
                .For<UserEntity>("");
        });
    }

    [Fact]
    public void OnUnknownType_WithNullHandler_ThrowsArgumentNullException()
    {
        // Arrange
        var record = CreateStreamRecord("INSERT");

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() =>
        {
            record.Process()
                .WithDiscriminator("EntityType")
                .OnUnknownType(null!);
        });
    }

    [Fact]
    public async Task ProcessAsync_WithFiltersOnRegistration_AppliesFilters()
    {
        // Arrange
        var newImage = CreateUserImage(name: "Active User", entityType: "User");
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var handlerExecuted = false;

        // Act
        await record.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .Where(u => u.Name.Contains("Active"))
                .OnInsert(async (_, user) =>
                {
                    handlerExecuted = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        handlerExecuted.Should().BeTrue();
    }

    [Fact]
    public async Task ProcessAsync_WithFailingFilter_SkipsHandler()
    {
        // Arrange
        var newImage = CreateUserImage(name: "Inactive User", entityType: "User");
        var record = CreateStreamRecord("INSERT", newImage: newImage);

        var handlerExecuted = false;

        // Act
        await record.Process()
            .WithDiscriminator("EntityType")
            .For<UserEntity>("User")
                .Where(u => u.Name.Contains("Active"))
                .OnInsert(async (_, user) =>
                {
                    handlerExecuted = true;
                    await Task.CompletedTask;
                })
            .ProcessAsync();

        // Assert
        handlerExecuted.Should().BeFalse();
    }

    // Registry lookup tests

    [Fact]
    public void For_WithoutRegistry_ThrowsInvalidOperationException()
    {
        // Arrange
        var record = CreateStreamRecord(
            "INSERT",
            newImage: new Dictionary<string, LambdaAttributeValue>
            {
                ["PK"] = new LambdaAttributeValue { S = "USER#123" },
                ["SK"] = new LambdaAttributeValue { S = "USER#123" },
                ["EntityType"] = new LambdaAttributeValue { S = "User" },
                ["Name"] = new LambdaAttributeValue { S = "John Doe" }
            });

        var builder = record.Process().WithDiscriminator("EntityType");

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => builder.For<UserEntity>());
        exception.Message.Should().Contain("without discriminator registry");
        exception.Message.Should().Contain("table.OnStream(record)");
    }

    // WithRegistry is public (and hidden from IntelliSense) because the generated OnStream method of a table class calls it
    // from the assembly of the table class (GitHub issue #281)
    [Fact]
    public void WithRegistry_IsPublic_AndLetsForResolveTheDiscriminatorFromTheRegistry()
    {
        // Arrange
        var record = CreateStreamRecord(
            "INSERT",
            newImage: new Dictionary<string, LambdaAttributeValue>
            {
                ["PK"] = new LambdaAttributeValue { S = "USER#123" },
                ["EntityType"] = new LambdaAttributeValue { S = "User" }
            });
        var lookedUp = new List<Type>();

        // Act
        var builder = record.Process()
            .WithDiscriminator("EntityType")
            .WithRegistry(type =>
            {
                lookedUp.Add(type);
                return new DiscriminatorInfo
                {
                    Property = "EntityType",
                    Strategy = DiscriminatorStrategy.ExactMatch,
                    Value = "User"
                };
            });
        var registration = builder.For<UserEntity>();

        // Assert
        registration.Should().NotBeNull();
        lookedUp.Should().ContainSingle().Which.Should().Be(typeof(UserEntity));
        typeof(DiscriminatorStreamProcessorBuilder).GetMethod(nameof(DiscriminatorStreamProcessorBuilder.WithRegistry))!
            .IsPublic.Should().BeTrue();
    }

    [Fact]
    public void WithRegistry_WithNullLookup_Throws()
    {
        var record = CreateStreamRecord("INSERT", newImage: new Dictionary<string, LambdaAttributeValue>());

        var act = () => record.Process().WithDiscriminator("EntityType").WithRegistry(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
