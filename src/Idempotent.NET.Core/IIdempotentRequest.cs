namespace Idempotent;

/// <summary>
/// Marker interface for mediator requests (e.g. MediatR or Mediator) that should be
/// processed idempotently.  Implement this interface on your command/request type to opt
/// in to deduplication via <c>Idempotent.NET.Mediator</c>.
/// </summary>
/// <typeparam name="TResponse">The type returned by the request handler.</typeparam>
public interface IIdempotentRequest<TResponse>
{
    /// <summary>
    /// Gets the client-supplied idempotency key for this request.
    /// </summary>
    string IdempotencyKey { get; }
}
