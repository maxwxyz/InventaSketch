using System.Text.Json;
using InventaSketch.AddIn.Sidebar;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    public class SidebarBridgeTests
    {
        [Theory]
        [InlineData("https://app.inventasketch/sidebar.html?lang=de", true)]
        [InlineData("https://app.inventasketch.example/sidebar.html", false)]
        [InlineData("https://app.inventasketch:8080/sidebar.html", false)]
        [InlineData("http://app.inventasketch/sidebar.html", false)]
        [InlineData("https://app.inventasketch/another.html", false)]
        [InlineData("about:blank", false)]
        public void OnlyThePackagedEditorCanExchangeSlideMessages(string source, bool allowed)
            => Assert.Equal(allowed, TaskPaneControl.IsEditorPage(source));

        [Theory]
        [InlineData("new-slide", "{\"context\":\"new-slide\"}", true)]
        [InlineData("new-slide", "{\"context\":\"old-slide\"}", false)]
        [InlineData("new-slide", "{}", false)]
        [InlineData("", "{\"context\":\"\"}", false)]
        [InlineData("new-slide", "{\"context\":17}", false)]
        public void MutationsRequireTheCurrentWindowAndSlideContext(string current, string json, bool valid)
        {
            using var message = JsonDocument.Parse(json);
            Assert.Equal(valid, SidebarBridge.MatchesContext(current, message.RootElement));
        }

        [Fact]
        public void ExportDetectsSeparateShapesThatShareAnEngineId()
        {
            Assert.True(Connect.DuplicateExportIds(new[] { "gear", "shaft", "gear" }));
            Assert.False(Connect.DuplicateExportIds(new[] { "gear", "shaft" }));
            Assert.False(Connect.DuplicateExportIds(new[] { "gear" }));
        }
    }
}
