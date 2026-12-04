using System;
using System.Collections.Generic;
using InventaSketch.AddIn.OnSlide;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    public class WebModelTagTests
    {
        [Fact]
        public void RemovesExcludedSlidesAndReplacesStaleValuesAfterCleaning()
        {
            var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ISK_M_A"] = "original private data", ["ISK_M_A_N"] = "2", ["ISK_M_A_2"] = "private tail",
                ["ISK_M_B"] = "excluded slide", ["ISK_M_B_N"] = "2", ["ISK_M_B_2"] = "excluded tail"
            };
            var result = WebModelTags.Updated(saved, new[] { "a" }, new Dictionary<string, string> { ["a"] = "clean" });
            Assert.Single(result);
            Assert.Equal("clean", result["ISK_M_A"]);
        }

        [Fact]
        public void PreservesIndependentWebOnlyModelsAndTheirDeclaredParts()
        {
            var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ISK_M_X"] = "one", ["ISK_M_X_N"] = "2", ["ISK_M_X_2"] = "two",
                ["ISK_M_X_3"] = "another drawing", ["ISK_M_X_4"] = "obsolete"
            };
            var result = WebModelTags.Updated(saved, new[] { "x", "x_3" }, new Dictionary<string, string>());
            Assert.Equal(4, result.Count);
            Assert.Equal("two", result["ISK_M_X_2"]);
            Assert.Equal("another drawing", result["ISK_M_X_3"]);
            Assert.Equal("2", result["ISK_M_X_N"]);
        }

        [Fact]
        public void WritesLongModelsInOfficeJsTagFormatWithoutOverwritingAnIndependentDrawing()
        {
            var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["ISK_M_X"] = "old", ["ISK_M_X_2"] = "independent" };
            var value = new string('a', 30000) + "tail";
            var native = new Dictionary<string, string> { ["x"] = value };
            var result = WebModelTags.Updated(saved, new[] { "x" }, native);
            Assert.Equal("2", result["ISK_M_X_N"]);
            Assert.Equal(value, result["ISK_M_X"] + result["ISK_M_X_2"]);
            var collision = WebModelTags.Updated(saved, new[] { "x", "x_2" }, native);
            Assert.Single(collision);
            Assert.Equal("independent", collision["ISK_M_X_2"]);
        }
    }
}
