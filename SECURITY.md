# Security Policy

## Supported versions

| Version | Supported |
|---------|-----------|
| 0.x     | Yes       |

## Reporting a vulnerability

Please do **not** open a public GitHub issue for security vulnerabilities.

Instead, email **amsarveshpatil@gmail.com** with:
- A description of the vulnerability
- Steps to reproduce
- Potential impact

We will respond within 48 hours and coordinate a fix and disclosure timeline.

## Scope

- Idempotency store bypass or data leakage
- Cross-user key collision
- Denial-of-service via crafted idempotency keys
- Any issue allowing replay of responses to unauthorized users
