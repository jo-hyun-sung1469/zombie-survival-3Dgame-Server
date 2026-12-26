---
name: test-guide
description: >
  Guides writing unit tests for a C# .NET game server using xUnit and NSubstitute.
  Use whenever writing or fixing tests — including "write a test", "add unit tests",
  "test this method", or "why is this test failing".
  Consistently applies the Given-When-Then structure and Mock patterns.
---

## Test Framework

- **xUnit**: Test runner
- **NSubstitute**: Mocking (do not use Moq)
- **FluentAssertions**: Assertions

---

## Test Structure — Given-When-Then

Tests live in `zombie_survival-3Dgame_Server.Tests/{Domain}/` and mirror the domain folders. Real example: `Reward/RewardCalculatorTests.cs`.

```csharp
public sealed class RewardCalculatorTests
{
    [Theory]
    [InlineData(100f, 2, 10, 550)]
    public void Calculate_ValidInputs_ReturnsTruncatedGold(
        float survivalTime, int clearWave, int killZombies, int expectedGold)
    {
        // Given: inputs come from the theory.

        // When
        var result = RewardCalculator.Calculate(survivalTime, clearWave, killZombies);

        // Then
        result.Should().Be(expectedGold);
    }
}
```

- Mock collaborators with NSubstitute: `Substitute.For<IGameSessionService>()`, `.Returns(...)`, `Received(1)` / `DidNotReceive()`.
- Use the EF Core InMemory provider for persistence tests (see `Data/PlayerSaveConcurrencyTests.cs`); see `GameSession/SessionTestServices.cs` for shared fakes.

---

## Test Naming Convention

```
{Method}_{Condition}_{ExpectedResult}
```

---

## Running Tests

```bash
# All tests
dotnet test

# Specific project
dotnet test .\zombie_survival-3Dgame_Server.Tests\zombie_survival-3Dgame_Server.Tests.csproj

# Specific class
dotnet test --filter "FullyQualifiedName~RewardCalculatorTests"

# Verbose output
dotnet test --logger "console;verbosity=detailed"
```

---

## Rules

- No real network, MySQL, SMTP, or Redis calls in unit tests — use mocks, fakes, or EF InMemory
- No `Thread.Sleep` / `Task.Delay` — use `CancellationToken` or virtual time
- Max 5 assertions (Then) per test — split if you need more
- When testing server-authoritative logic, always use values the client could plausibly manipulate as input
