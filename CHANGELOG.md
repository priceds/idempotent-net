# Changelog

All notable changes to Idempotent.NET will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0-preview.1] - 2026-05-03

### Added
- ASP.NET Core idempotency middleware, endpoint extensions, and `[Idempotent]` attribute.
- Core idempotency models, request fingerprinting, response replay contracts, and store abstractions.
- Memory, Redis, raw SQL, and Entity Framework Core stores.
- MediatR-style pipeline behavior and outbound `HttpClient` idempotency-key handler.
- Roslyn analyzer/source-generator package, runnable samples, CI, release workflow, tests, and benchmarks.
