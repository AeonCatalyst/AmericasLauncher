// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using AmericasLauncher.Services;

// A wrong match puts another project's logo on a runner, which nothing else would notice.
internal static class RunnerLogoChecks
{
    public static void Run()
    {
        var builds = JsonSerializer.Deserialize<JsonElement>("""
            {
              "tequila": {"name":"tequila","repo":"neon-agi/tequila","status":"retired"},
              "recompdev-tequila": {"name":"tequila","repo":"recompdev/tequila","status":"testing"},
              "vodka": {"name":"vodka","repo":null,"status":"retired"},
              "vodka-continued": {"name":"vodka-continued","repo":"codefloe.com/ClemEsBot1/vodka-continued",
                "iconUrl":"https://img.example/continued.png","status":"testing"},
              "larp-more-better": {"name":"larp-more-better","repo":"larp-more-better/larp-more-better","status":"testing"},
              "larpcity": {"name":"larpcity","repo":"someone/larpcity","status":"testing"},
              "cnf": {"name":"LarpCity","repo":null,"iconUrl":"https://img.example/cnf.png","status":"testing"},
              "coroq": {"name":"coroq","repo":"rad:z4UZ@seed.radicle.garden","iconUrl":"https://img.example/coroq.jpeg","status":"testing"},
              "darner": {"name":"Darner","repo":"rad:z3UL@oak.radicle.garden","status":"testing"},
              "hosted": {"name":"Hosted","repo":"codefloe.com/Owner/Hosted","status":"testing"},
              "plain-http": {"name":"Plain HTTP","repo":null,"iconUrl":"http://img.example/a.png","status":"testing"},
              "brand-new": {"name":"BrandNew","repo":"dev/brand-new","iconUrl":"https://img.example/new.png","status":"testing"},
              "odd": 42
            }
            """);
        void Expect(string? url, string id, string title, string? gitUrl = null)
        {
            var found = RunnerLogos.UrlFor(builds, id, title, gitUrl);
            if (found != url) throw new Exception($"{title}: expected {url ?? "no picture"}, found {found ?? "no picture"}.");
        }

        // The repository decides between two builds with one name. Without it, the build still in testing does.
        Expect("https://github.com/recompdev.png?size=132", "tequila", "Tequila", "https://github.com/recompdev/tequila");
        Expect("https://github.com/recompdev.png?size=132", "tequila", "Tequila");
        Expect("https://github.com/neon-agi.png?size=132", "custom", "Tequila", "https://github.com/neon-agi/Tequila.git");
        Expect("https://img.example/continued.png", "custom", "My build", "https://git.example/ClemEsBot1/vodka-continued");

        // Runners without a repository, and the one PortWatch lists under another name.
        Expect("https://github.com/larp-more-better.png?size=132", "lmb", "Larp More Better");
        Expect("https://img.example/coroq.jpeg", "coroq", "Coroq", "https://git.example/InternalEXE/coroq");
        Expect("https://img.example/cnf.png", "cnf-community", "Larpcity (Community)");
        Expect("https://codefloe.com/Owner.png", "hosted", "Hosted");

        // A runner added later needs nothing in the launcher.
        Expect("https://img.example/new.png", "brandnew", "Brand New");

        // No picture, an address that is not https, and a build PortWatch does not list.
        Expect(null, "vodka", "Vodka", "https://git.example/github/git.vodka.build--skuza--vodka");
        Expect(null, "darner", "Darner", "https://git.example/TrustNo1/Darner.git");
        Expect(null, "plain-http", "Plain HTTP");
        Expect(null, "custom", "Custom Runner 1", "");
    }
}
