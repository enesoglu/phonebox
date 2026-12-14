using PhoneBox.Agent;
using Xunit;

public sealed class UnixCodexBarSmokeTests
{
    [Fact]
    public async Task OfficialCliIsDiscoveredAndReturnsSignedOutProvider()
    {
        var expected = Environment.GetEnvironmentVariable("EXPECTED_CODEXBAR");
        Assert.False(string.IsNullOrWhiteSpace(expected));
        var path = CodexBar.FindCli();
        Assert.Equal(expected, path);
        var providers = await CodexBar.ReadAsync(path!, CancellationToken.None);
        var openCode = Assert.Single(providers, p => p.Id == "opencode");
        Assert.NotNull(openCode.Error);
    }

    [Fact]
    public async Task ExistingCliParsesCamelCaseQuotaAndCost()
    {
        var dir = Directory.CreateTempSubdirectory("phonebox-codexbar-");
        var originalPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            var script = Path.Combine(dir.FullName, "codexbar");
            await File.WriteAllTextAsync(script, """
                #!/bin/sh
                case "$*" in
                  'usage --json')
                    printf '%s\n' '[{"provider":"opencode","usage":{"primary":{"usedPercent":28,"windowMinutes":300,"resetsAt":"2026-12-14T15:00:00Z"},"secondary":{"usedPercent":59,"windowMinutes":10080}}}]'
                    ;;
                  'cost --days 30 --format json')
                    printf '%s\n' '[{"provider":"codex","historyDays":30,"last30DaysCostUSD":12.5,"last30DaysTokens":250000}]'
                    ;;
                  *) exit 64 ;;
                esac
                """.Replace("\r\n", "\n"));
            if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            Environment.SetEnvironmentVariable("PATH", dir.FullName + Path.PathSeparator + originalPath);

            var path = CodexBar.FindCli();
            Assert.Equal(script, path);
            var quota = Assert.Single(await CodexBar.ReadAsync(path!, CancellationToken.None));
            Assert.Equal("opencode", quota.Id);
            Assert.Null(quota.Error);
            Assert.Collection(quota.Limits,
                limit =>
                {
                    Assert.Equal(28, limit.Percent);
                    Assert.Equal(DateTimeOffset.Parse("2026-12-14T15:00:00Z").ToUnixTimeMilliseconds(), limit.ResetsAt);
                },
                limit => Assert.Equal(59, limit.Percent));

            var cost = Assert.IsType<QuotaOverview>(await CodexBar.ReadCostAsync(path!, CancellationToken.None));
            Assert.Equal(12.5, cost.TotalCost);
            Assert.Equal(250000, cost.TotalTokens);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", originalPath);
            dir.Delete(recursive: true);
        }
    }
}
