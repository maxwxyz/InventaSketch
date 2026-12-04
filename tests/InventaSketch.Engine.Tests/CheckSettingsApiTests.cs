using System;
using System.Linq;
using System.Text.Json;
using InventaSketch.Core;
using Xunit;

namespace InventaSketch.Engine.Tests
{
    public class CheckSettingsApiTests
    {
        private static readonly EngineApi Api = new(ModuleCatalog.CreateDefault());
        private static JsonElement Call(string method, object args) => EngineApiTests.Call(Api, method, args);

        [Fact]
        public void SelectionOffersLimitsBeforeAnyFindingAndRemembersThemAcrossUndoAndReopen()
        {
            var session = Call("createSession", new { lang = "de" }).GetProperty("session").GetString()!;
            var id = EngineApiTests.Insert(Api, session, "auto.ttc", 50, 50);
            const string key = "auto.ttc.low";
            JsonElement Limit(string s) => Call("checkLimits", new { session = s, id }).EnumerateArray().Single();
            var initial = Limit(session);
            Assert.Equal(key, initial.GetProperty("key").GetString());
            Assert.Equal(2, initial.GetProperty("min").GetDouble());
            Assert.False(initial.GetProperty("hasUpper").GetBoolean());
            Assert.False(initial.GetProperty("custom").GetBoolean());

            Call("setCheckThreshold", new { session, key, lower = 3.5 });
            var revision = Api.Sessions.Get(session).Revision;
            Call("setCheckThreshold", new { session, key, lower = 3.5 });
            Assert.Equal(revision, Api.Sessions.Get(session).Revision);
            Assert.Throws<ArgumentException>(() => Call("setCheckThreshold", new { session, key, upper = 5 }));
            Assert.Equal(3.5, Limit(session).GetProperty("min").GetDouble());
            Call("undo", new { session });
            Assert.False(Limit(session).GetProperty("custom").GetBoolean());
            Call("redo", new { session });

            var json = Call("saveDocument", new { session }).GetProperty("json").GetString();
            var reopened = Call("openDocument", new { json }).GetProperty("session").GetString()!;
            Assert.Equal(3.5, Limit(reopened).GetProperty("min").GetDouble());
            Call("setCheckThreshold", new { session = reopened, key });
            Assert.False(Limit(reopened).GetProperty("custom").GetBoolean());
        }

        [Fact]
        public void PresentationLimitsOverrideOldUnitModelsIncludingResetAndUndo()
        {
            var old = Call("createSession", new { }).GetProperty("session").GetString()!;
            var id = EngineApiTests.Insert(Api, old, "auto.ttc", 30, 30);
            const string key = "auto.ttc.low";
            Call("setCheckThreshold", new { session = old, key, lower = 4.5 });
            var payload = Call("exportCompact", new { session = old, ids = new[] { id } }).GetProperty("payload").GetString()!;
            var session = Call("createSession", new { checkThresholds = new { } }).GetProperty("session").GetString()!;
            JsonElement Limits(JsonElement state) => state.GetProperty("checkThresholds");
            var loaded = Call("importCompact", new { session, payload });
            Assert.Empty(Limits(loaded).EnumerateObject());
            var set = Call("setCheckThreshold", new { session, key, lower = 3.5 }).GetProperty("state");
            Assert.Contains(id, set.GetProperty("changed").EnumerateArray().Select(x => x.GetString()));
            Assert.Empty(Limits(Call("undo", new { session })).EnumerateObject());
            Assert.Equal(3.5, Limits(Call("redo", new { session })).GetProperty(key).GetProperty("min").GetDouble());
            Call("setCheckThreshold", new { session, key });
            Assert.Empty(Limits(Call("importCompact", new { session, payload })).EnumerateObject());
            var overrides = new System.Collections.Generic.Dictionary<string, object> { [key] = new { min = 6 } };
            var fromHost = Call("importCompact", new { session, payload, checkThresholds = overrides });
            var echoed = Call("hostThresholds", new { session, checkThresholds = overrides });
            Assert.Equal(fromHost.GetProperty("revision").GetInt32(), echoed.GetProperty("revision").GetInt32());
            Assert.Equal(6, Limits(echoed).GetProperty(key).GetProperty("min").GetDouble());
            var blank = Call("createSession", new { }).GetProperty("session").GetString();
            Assert.False(Call("hostThresholds", new { session = blank, checkThresholds = overrides }).GetProperty("canUndo").GetBoolean());
        }

        [Fact]
        public void SourcesListEquationsInTheSelectedLanguageBeforeAnyValuesAreEntered()
        {
            var session = Call("createSession", new { lang = "en" }).GetProperty("session").GetString()!;
            var id = EngineApiTests.Insert(Api, session, "elec.resistor", 50, 50);
            JsonElement Ohm(string lang) => Call("valueSources", new { session, id, lang }).EnumerateArray()
                .Single(row => row.GetProperty("id").GetString() == "elec.ohm");
            var english = Ohm("en");
            var german = Ohm("de");
            Assert.Equal("S7", english.GetProperty("source").GetString());
            Assert.Equal(ValueSources.Get("S7")!.De, german.GetProperty("citation").GetString());
            Assert.NotEqual(english.GetProperty("name").GetString(), german.GetProperty("name").GetString());
            Assert.DoesNotContain("{", german.GetProperty("formula").GetString());
        }
    }
}
