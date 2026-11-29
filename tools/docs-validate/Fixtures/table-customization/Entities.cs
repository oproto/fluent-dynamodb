// Fixture "table-customization": the e-commerce entities and the custom public EcommerceTable methods of
// docs/advanced-topics/TableGenerationCustomization.md, so the usage blocks of that page ("Step 3", "Usage",
// "Consumer code") can call the methods the page's partial classes add. OrderLine and Payment have internal
// accessors ([GenerateEntityProperty] and [GenerateAccessors] with AccessModifier.Internal), so a snippet
// compiled against this assembly cannot reach table.OrderLines or table.Payments, as the page says.
// The partial class bodies are the user code shown on the page; the entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";

    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#LINE#{LineNumber:D3}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }

    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("productName")]
    public string ProductName { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
public partial class Payment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#PAYMENT")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("paymentId")]
    public string PaymentId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("method")]
    public string Method { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
}

// Basic pattern: Step 2
public partial class EcommerceTable
{
    /// <summary>
    /// Gets all order lines for a specific order with validation.
    /// </summary>
    public async Task<List<OrderLine>> GetOrderLinesAsync(string customerId, string orderId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
            throw new ArgumentException("Customer ID is required", nameof(customerId));
        
        if (string.IsNullOrWhiteSpace(orderId))
            throw new ArgumentException("Order ID is required", nameof(orderId));
        
        return await OrderLines.Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))  // Internal accessor
            .ToListAsync();
    }
    
    /// <summary>
    /// Adds a new order line with validation and automatic line numbering.
    /// </summary>
    public async Task<OrderLine> AddOrderLineAsync(
        string customerId, 
        string orderId, 
        string productId, 
        int quantity, 
        decimal price)
    {
        // Validation
        if (quantity <= 0)
            throw new ArgumentException("Quantity must be positive", nameof(quantity));
        
        if (price < 0)
            throw new ArgumentException("Price cannot be negative", nameof(price));
        
        // Get existing lines to determine next line number
        var existingLines = await GetOrderLinesAsync(customerId, orderId);
        var nextLineNumber = existingLines.Any() 
            ? existingLines.Max(l => l.LineNumber) + 1 
            : 1;
        
        var line = new OrderLine
        {
            CustomerId = customerId,
            OrderId = orderId,
            LineNumber = nextLineNumber,
            ProductId = productId,
            Quantity = quantity,
            Price = price
        };
        
        await OrderLines.Put(line).PutAsync();  // Internal accessor
        
        return line;
    }
    
    /// <summary>
    /// Updates the quantity of an order line with validation.
    /// </summary>
    public async Task UpdateOrderLineQuantityAsync(
        string customerId, 
        string orderId, 
        int lineNumber, 
        int newQuantity)
    {
        if (newQuantity <= 0)
            throw new ArgumentException("Quantity must be positive", nameof(newQuantity));
        
        await OrderLines.Update(customerId, OrderLine.Keys.Sk(orderId, lineNumber))  // Internal accessor
            .Set(x => new OrderLineUpdateModel { Quantity = newQuantity })
            .UpdateAsync();
    }
    
    /// <summary>
    /// Removes an order line.
    /// </summary>
    public async Task RemoveOrderLineAsync(string customerId, string orderId, int lineNumber)
    {
        await OrderLines.Delete(customerId, OrderLine.Keys.Sk(orderId, lineNumber))  // Internal accessor
            .DeleteAsync();
    }
}

// Advanced pattern: business logic
public partial class EcommerceTable
{
    /// <summary>
    /// Creates a complete order with lines in a single transaction.
    /// </summary>
    public async Task<Order> CreateOrderAsync(
        string customerId, 
        string orderId, 
        List<(string ProductId, int Quantity, decimal Price)> items)
    {
        if (!items.Any())
            throw new ArgumentException("Order must have at least one item", nameof(items));
        
        // Calculate total
        var total = items.Sum(i => i.Quantity * i.Price);
        
        // Create order
        var order = new Order
        {
            CustomerId = customerId,
            OrderId = orderId,
            Total = total,
            Status = "pending"
        };
        
        // Create order lines
        var lines = items.Select((item, index) => new OrderLine
        {
            CustomerId = customerId,
            OrderId = orderId,
            LineNumber = index + 1,
            ProductId = item.ProductId,
            Quantity = item.Quantity,
            Price = item.Price
        }).ToList();
        
        // Create everything atomically
        var transaction = DynamoDbTransactions.Write
            .Add(Orders.Put(order));
        
        foreach (var line in lines)
        {
            transaction.Add(OrderLines.Put(line));  // Internal accessor
        }
        
        await transaction.ExecuteAsync();
        
        return order;
    }
    
    /// <summary>
    /// Cancels an order and removes all associated lines.
    /// </summary>
    public async Task CancelOrderAsync(string customerId, string orderId)
    {
        // Get all order lines
        var lines = await QueryOrderLinesAsync(customerId, orderId);
        
        // Mark the order cancelled and delete the lines atomically
        var transaction = DynamoDbTransactions.Write
            .Add(Orders.Update(customerId, Order.Keys.Sk(orderId))
                .Set(x => new OrderUpdateModel { Status = "cancelled" }));
        
        foreach (var line in lines)
        {
            transaction.Add(OrderLines.Delete(customerId, OrderLine.Keys.Sk(orderId, line.LineNumber)));  // Internal accessor
        }
        
        await transaction.ExecuteAsync();
    }
    
    /// <summary>
    /// Gets the complete order with all lines.
    /// </summary>
    public async Task<(Order Order, List<OrderLine> Lines)> GetCompleteOrderAsync(
        string customerId, 
        string orderId)
    {
        var order = await Orders.Get(customerId, Order.Keys.Sk(orderId)).GetItemAsync();
        if (order == null)
            throw new InvalidOperationException($"Order {orderId} not found");
        
        // Lines are a different entity type, so they are queried separately
        var lines = await QueryOrderLinesAsync(customerId, orderId);
        
        return (order, lines);
    }
    
    /// <summary>
    /// Recalculates and updates the order total based on current lines.
    /// </summary>
    public async Task RecalculateOrderTotalAsync(string customerId, string orderId)
    {
        var lines = await QueryOrderLinesAsync(customerId, orderId);
        var newTotal = lines.Sum(l => l.Quantity * l.Price);
        
        await Orders.Update(customerId, Order.Keys.Sk(orderId))
            .Set(x => new OrderUpdateModel { Total = newTotal })
            .UpdateAsync();
    }
    
    private async Task<List<OrderLine>> QueryOrderLinesAsync(string customerId, string orderId)
    {
        return await OrderLines.Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))
            .ToListAsync();
    }
}

// Complete example: DTOs and public methods
public partial class EcommerceTable
{
    // Public DTOs
    public class OrderLineDto
    {
        public int LineNumber { get; set; }
        public string ProductId { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal Price { get; set; }
        public decimal LineTotal => Quantity * Price;
    }
    
    public class CompleteOrderDto
    {
        public string OrderId { get; set; } = string.Empty;
        public string CustomerId { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public List<OrderLineDto> Lines { get; set; } = new();
        public PaymentInfo? Payment { get; set; }
    }
    
    public class PaymentInfo
    {
        public string PaymentId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Method { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
    
    // Public methods
    public async Task<string> CreateOrderAsync(
        string customerId,
        List<OrderLineDto> items)
    {
        var orderId = Guid.NewGuid().ToString();
        var total = items.Sum(i => i.LineTotal);
        
        var order = new Order
        {
            CustomerId = customerId,
            OrderId = orderId,
            Total = total,
            Status = "pending",
            CreatedAt = DateTime.UtcNow
        };
        
        var transaction = DynamoDbTransactions.Write.Add(Orders.Put(order));
        
        foreach (var (item, index) in items.Select((i, idx) => (i, idx)))
        {
            var line = new OrderLine
            {
                CustomerId = customerId,
                OrderId = orderId,
                LineNumber = index + 1,
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                Quantity = item.Quantity,
                Price = item.Price
            };
            transaction.Add(OrderLines.Put(line));
        }
        
        await transaction.ExecuteAsync();
        return orderId;
    }
    
    public async Task<CompleteOrderDto?> GetOrderAsync(string customerId, string orderId)
    {
        var order = await Orders.Get(customerId, Order.Keys.Sk(orderId)).GetItemAsync();
        
        if (order == null)
            return null;
        
        var lines = await OrderLines
            .Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))
            .ToListAsync();
        
        var payment = await Payments.Get(customerId, Payment.Keys.Sk(orderId)).GetItemAsync();
        
        return new CompleteOrderDto
        {
            OrderId = order.OrderId,
            CustomerId = order.CustomerId,
            Total = order.Total,
            Status = order.Status,
            CreatedAt = order.CreatedAt,
            Lines = lines.Select(l => new OrderLineDto
            {
                LineNumber = l.LineNumber,
                ProductId = l.ProductId,
                ProductName = l.ProductName,
                Quantity = l.Quantity,
                Price = l.Price
            }).ToList(),
            Payment = payment != null ? new PaymentInfo
            {
                PaymentId = payment.PaymentId,
                Amount = payment.Amount,
                Method = payment.Method,
                Status = payment.Status
            } : null
        };
    }
    
    public async Task ProcessPaymentAsync(
        string customerId,
        string orderId,
        string paymentMethod,
        decimal amount)
    {
        var paymentId = Guid.NewGuid().ToString();
        
        var payment = new Payment
        {
            CustomerId = customerId,
            OrderId = orderId,
            PaymentId = paymentId,
            Amount = amount,
            Method = paymentMethod,
            Status = "completed"
        };
        
        await DynamoDbTransactions.Write
            .Add(Payments.Put(payment))
            .Add(Orders.Update(customerId, Order.Keys.Sk(orderId))
                .Set(x => new OrderUpdateModel { Status = "paid" }))
            .ExecuteAsync();
    }
}
