using Idempotent;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("orders")]
public sealed class OrdersController : ControllerBase
{
    [HttpPost]
    [Idempotent]
    public IActionResult Create([FromBody] CreateOrderRequest req) =>
        CreatedAtAction(
            nameof(Create),
            new { id = Guid.NewGuid() },
            new OrderResponse(Guid.NewGuid(), req.Sku, req.Quantity));

    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id) => Ok(new OrderResponse(id, "SKU-001", 1));
}

public sealed record CreateOrderRequest(string Sku, int Quantity);
public sealed record OrderResponse(Guid Id, string Sku, int Quantity);
