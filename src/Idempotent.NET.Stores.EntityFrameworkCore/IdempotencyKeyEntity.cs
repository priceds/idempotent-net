using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Idempotent.Stores.EntityFrameworkCore;

/// <summary>
/// Entity Framework Core entity that represents a single idempotency entry in the database.
/// Use <see cref="IdempotencyDbContextExtensions.AddIdempotencyKeys"/> to configure its mapping.
/// </summary>
[Table("idempotency_keys")]
public sealed class IdempotencyKeyEntity
{
    /// <summary>Gets or sets the deterministic storage key (SHA-256 hex of the composite key).</summary>
    [Key]
    [Column("storage_key")]
    [MaxLength(64)]
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the integer representation of <see cref="Idempotent.IdempotencyState"/>.</summary>
    [Column("state")]
    public int State { get; set; }

    /// <summary>Gets or sets the lower-case hex fingerprint of the original request.</summary>
    [Column("fingerprint_hex")]
    [MaxLength(64)]
    public string FingerprintHex { get; set; } = string.Empty;

    /// <summary>Gets or sets the UTC ticks when this entry was created.</summary>
    [Column("created_at_ticks")]
    public long CreatedAtTicks { get; set; }

    /// <summary>Gets or sets the UTC ticks when this entry completed, or null if still in-flight.</summary>
    [Column("completed_at_ticks")]
    public long? CompletedAtTicks { get; set; }

    /// <summary>Gets or sets the UTC ticks after which the in-flight lease may be stolen.</summary>
    [Column("lease_expires_at_ticks")]
    public long LeaseExpiresAtTicks { get; set; }

    /// <summary>Gets or sets the UTC ticks after which this entry may be purged.</summary>
    [Column("expires_at_ticks")]
    public long ExpiresAtTicks { get; set; }

    /// <summary>Gets or sets the HTTP status code of the stored response, or null if not yet completed.</summary>
    [Column("response_status_code")]
    public int? ResponseStatusCode { get; set; }

    /// <summary>Gets or sets the JSON-serialised response headers, or null.</summary>
    [Column("response_headers_json")]
    public string? ResponseHeadersJson { get; set; }

    /// <summary>Gets or sets the Base-64-encoded response body, or null.</summary>
    [Column("response_body_base64")]
    public string? ResponseBodyBase64 { get; set; }

    /// <summary>Gets or sets the Content-Type of the stored response, or null.</summary>
    [Column("response_content_type")]
    public string? ResponseContentType { get; set; }

    /// <summary>Gets or sets a value indicating whether the stored body was truncated.</summary>
    [Column("response_body_truncated")]
    public bool ResponseBodyTruncated { get; set; }
}
