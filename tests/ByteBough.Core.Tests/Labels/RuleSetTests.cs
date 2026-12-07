using ByteBough.Core.Labels;

namespace ByteBough.Core.Tests.Labels;

public class RuleSetTests
{
    [Fact]
    public void Built_in_rules_load_at_version_1()
    {
        var rules = RuleSet.LoadBuiltIn();

        Assert.Equal(1, rules.Version);
        Assert.NotEmpty(rules.Rules);
    }

    [Fact]
    public void Every_built_in_rule_has_an_id_chip_and_reason()
    {
        var rules = RuleSet.LoadBuiltIn().Rules;

        Assert.All(rules, rule =>
        {
            Assert.False(string.IsNullOrWhiteSpace(rule.Id));
            Assert.False(string.IsNullOrWhiteSpace(rule.Chip), rule.Id);
            Assert.False(string.IsNullOrWhiteSpace(rule.Reason), rule.Id);
        });
        Assert.Equal(rules.Count, rules.Select(r => r.Id).Distinct().Count());
    }

    [Fact]
    public void Parse_reads_every_field()
    {
        var rules = RuleSet.Parse("""
            { "version": 3, "rules": [
              { "id": "npm", "kind": "Cache", "pattern": "{LocalAppData}\\npm-cache", "chip": "Cache · safe", "reason": "Rebuilds itself." }
            ] }
            """);

        Assert.Equal(3, rules.Version);
        Assert.Equal(new PathRule("npm", LabelKind.Cache, @"{LocalAppData}\npm-cache", "Cache · safe", "Rebuilds itself."), Assert.Single(rules.Rules));
    }

    [Fact]
    public void Unknown_kind_throws_naming_the_rule()
    {
        var error = Assert.Throws<InvalidDataException>(() => RuleSet.Parse("""
            { "version": 1, "rules": [ { "id": "sparkly-rule", "kind": "Sparkly", "pattern": "{Windows}", "chip": "x", "reason": "y" } ] }
            """));

        Assert.Contains("sparkly-rule", error.Message);
    }

    [Fact]
    public void Missing_reason_throws_naming_the_rule()
    {
        var error = Assert.Throws<InvalidDataException>(() => RuleSet.Parse("""
            { "version": 1, "rules": [ { "id": "no-reason", "kind": "Cache", "pattern": "{Windows}", "chip": "x" } ] }
            """));

        Assert.Contains("no-reason", error.Message);
    }

    [Fact]
    public void Unknown_token_throws_naming_the_rule()
    {
        var error = Assert.Throws<InvalidDataException>(() => RuleSet.Parse("""
            { "version": 1, "rules": [ { "id": "bad-token", "kind": "Cache", "pattern": "{Nowhere}\\cache", "chip": "x", "reason": "y" } ] }
            """));

        Assert.Contains("bad-token", error.Message);
    }

    [Fact]
    public void Bad_JSON_throws_InvalidDataException()
    {
        Assert.Throws<InvalidDataException>(() => RuleSet.Parse("{ \"version\": 1, \"rules\": [ "));
    }
}
