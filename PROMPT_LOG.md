# AI Prompt Log — Kibo SDET Challenge

This document records my AI usage across all tasks, showing how I leveraged GenAI as a force multiplier while applying engineering judgment to evaluate, refine, and integrate the output.

---

## Prompt 1 — Task 1 (Platform Shift: Anti-Pattern Analysis)

**Tool:** Kiro (Claude-based AI IDE)

**Prompt Summary:** "Read the legacy OrderTests.cs and identify every anti-pattern related to HttpClient usage, test isolation, configuration, and maintainability."

**Outcome:** The AI correctly identified all 5 major anti-patterns:
1. `HttpClient` instantiated per test method (no reuse, no disposal)
2. Hardcoded `http://localhost:5000` URL repeated 4 times
3. `x-kibo-tenant` header logic copy-pasted into every test
4. Inline raw JSON strings for order construction (fragile, not type-safe)
5. `Thread.Sleep(6000)` for async status transition (brittle, slow, CI-hostile)

**What I kept:** Used the full list as my refactoring checklist.

**What I added:** The AI didn't explicitly call out the lack of `IDisposable` pattern on the test class for proper HttpClient cleanup. I added that myself — implemented `IDisposable` on the test class to properly manage client lifecycle.

---

## Prompt 2 — Task 1 (Platform Shift: KiboApiClient Design)

**Tool:** Kiro (Claude-based AI IDE)

**Prompt Summary:** "Design a reusable API client wrapper that centralizes HttpClient lifecycle, supports configurable base URL (via env var/constructor), handles tenant headers, and provides typed JSON deserialization. Include timing capture and optional request/response logging."

**Outcome:** The AI generated a solid initial skeleton with:
- Constructor parameter hierarchy (explicit → env var → default)
- Generic `PostAsync<T>` / `GetAsync<T>` methods
- `Stopwatch`-based timing
- `StringBuilder`-based log formatting

**What I modified:**
- Added the `_ownsHttpClient` flag to properly handle disposal only when the client owns the HttpClient (important for DI scenarios and integration test hosts)
- Changed the JSON serializer options to use `camelCase` naming policy to match the API's conventions
- Added graceful `JsonException` handling in deserialization (the AI had a bare try/catch that swallowed all exceptions)
- Added body truncation in response logging (2000 char limit) to prevent log pollution from large payloads

**What I rejected:** The AI initially suggested using `DelegatingHandler` middleware for logging. While elegant, it adds complexity for a testing framework where we control every call site. The simpler approach of logging within `SendAsync` is more transparent and easier to debug.

---

## Prompt 3 — Task 2 (Fluent Builder Pattern)

**Tool:** Kiro (Claude-based AI IDE)

**Prompt Summary:** "Generate a fluent OrderBuilder with sensible defaults, random data generation, and support for explicit line items. Include a nested LineItemBuilder. The builder should produce a valid order with zero configuration."

**Outcome:** The AI generated a builder with chainable methods and a `Random()` factory method on `LineItemBuilder`.

**What I modified:**
- Changed `WithItems(int count)` to use `Enumerable.Range` + LINQ `Select` instead of a manual for-loop — more idiomatic C#
- Modified the default email to use `Guid.NewGuid():N` format (no hyphens) to ensure uniqueness across parallel test runs
- Added the `WithLineItems(params LineItem[] items)` overload to support both explicit items AND the empty-array edge case (passing zero params results in an empty list)
- Moved `Random` instance to a static field on `LineItemBuilder` to avoid repeated allocation

**What I rejected:** The AI suggested making `OrderBuilder` immutable (returning a new instance on each `.With*()` call). While functionally pure, this is unnecessary overhead for a test utility and makes debugging harder (can't inspect intermediate state). Kept the mutable fluent pattern, which is standard for test builders.

---

## Prompt 4 — Task 3 (Polling Utility Design)

**Tool:** Kiro (Claude-based AI IDE)

**Prompt Summary:** "Create a generic async Poller.WaitUntilAsync utility that replaces Thread.Sleep. Requirements: configurable interval (default 500ms), configurable timeout (default 15s), throws TimeoutException with last observed state on failure, supports CancellationToken, works with any async operation."

**Outcome:** The AI produced a working implementation using `DateTime.UtcNow` comparison for timeout tracking.

**What I modified:**
- Added an `attempts` counter to include in the timeout exception message — knowing "3 attempts in 15s" vs "30 attempts in 15s" helps diagnose whether the issue is action speed vs. condition never being true
- Improved the timeout message format to include both elapsed seconds and attempt count
- Added `lastException` tracking so that if the action itself throws (e.g., network timeout), the final TimeoutException includes that context rather than just reporting `<null>`

**What I considered but didn't change:** Considered using `Stopwatch` instead of `DateTime.UtcNow` for more precise timing. Decided against it because:
1. At 500ms polling intervals, millisecond precision doesn't matter
2. `DateTime.UtcNow` is more readable and debuggable
3. `Stopwatch` would be overkill for this use case

---

## Prompt 5 — Task 4 (AI-Driven Edge Cases)

**Tool:** Kiro (Claude-based AI IDE)

**Prompt Summary:** "Analyze the OrdersController source code and identify 5 destructive/edge-case test scenarios. Focus on: missing validation, injection vulnerabilities, boundary conditions, and business logic gaps. For each scenario, describe the expected behavior, the likely actual behavior based on the code, and the security/business impact."

**Outcome:** The AI identified 7 potential scenarios. I selected the 5 most impactful:
1. SQL injection in tenant header — tests security hygiene
2. Negative unit price — tests financial validation
3. Extremely long email (300+ chars) — tests field length boundaries
4. Empty lineItems array — tests business rule enforcement
5. Zero quantity — tests numeric boundary validation

**What I rejected:**
- "Missing customerEmail field entirely" — after reading the C# model, I noted `CustomerEmail` has a default of `string.Empty`, so JSON with a missing field would just use the default. This would pass silently and isn't as interesting as the others.
- "Unicode/special characters in email" — while the AI flagged this, the mock API's in-memory storage doesn't have encoding issues. This would only be meaningful against a real database. Kept it in my notes for a production test suite but dropped it from the 5.

**Key insight:** By reading the controller source code, I confirmed that the API performs ZERO input validation beyond the tenant header check. Every edge case "succeeds" with 201. I documented each as a bug report with the security/business impact clearly stated.

---

## Prompt 6 — Task 6 (Test Observability Design)

**Tool:** Kiro (Claude-based AI IDE)

**Prompt Summary:** "The reviewers' scorecards show that the #1 differentiator between Senior and Mid-level SDET candidates is whether observability logs are automatically shown on test failure. The previous approach (inline logging in SendAsync) captures logs but never surfaces them when assertions fail. How should I redesign this using DelegatingHandler + Console.WriteLine so xUnit automatically captures and displays diagnostics?"

**Outcome:** The AI explained why DelegatingHandler is the industry-standard approach:
- Sits in the HttpClient pipeline transparently (separation of concerns)
- Console.WriteLine output is captured by xUnit and shown on test failure automatically
- No manual assertion message construction needed per-test
- Composable — can chain handlers for auth, retry, caching without coupling

**What I implemented:**
- `ObservabilityHandler : DelegatingHandler` — intercepts all HTTP traffic
- Injects `x-correlation-id` header on every request (unique per request)
- Writes `[correlationId] METHOD URL → STATUS (timing)` to Console
- Encodes request/response logs as Base64 in response headers for programmatic access
- Client extracts diagnostics from headers and populates `ApiResponse<T>`

**What I changed from the AI's suggestion:**
- AI suggested storing diagnostics in `AsyncLocal<T>` or `ConcurrentDictionary` — rejected because response headers are simpler and thread-safe without external state
- AI suggested writing full request/response bodies to console — I added truncation (200 chars for console, 500 chars in stored logs) to prevent CI log pollution
- Added Base64 encoding for header values to handle newlines and special characters safely

**Key insight:** The critical difference is that with `Console.WriteLine`, xUnit's test runner captures stdout per-test and includes it in failure output. Previous approach required manual inclusion of `response.RequestLog` in every assertion message — which is easy to forget and defeats the "self-diagnosing" requirement.

---

## Summary

Throughout this assessment, I used Kiro (Claude-based) as my primary AI tool for:
- Code analysis and anti-pattern identification
- Scaffolding initial implementations
- Design decision exploration (presenting tradeoffs)
- Edge case brainstorming

My approach: **Generate → Evaluate → Refine → Integrate**

I never accepted AI output verbatim. Each suggestion went through a mental checklist:
- Does this match the project's conventions and target framework?
- Are there edge cases the AI missed?
- Is this the simplest solution that solves the problem?
- Would another SDET be able to read and maintain this?

The AI was most valuable for: boilerplate reduction, pattern scaffolding, and systematic edge case identification. My engineering judgment was most valuable for: API design decisions, disposal/lifecycle management, and understanding what the mock API actually does vs. what production should do.
