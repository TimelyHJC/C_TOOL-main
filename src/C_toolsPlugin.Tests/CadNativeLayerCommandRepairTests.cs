using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace C_toolsPlugin.Tests;

[TestClass]
public class CadNativeLayerCommandRepairTests
{
    [TestMethod]
    public void LayerCommandNames_IncludesLayfrzForLegacyLispCleanup()
    {
        CollectionAssert.Contains(CadNativeLayerCommandRepair.LayerCommandNames, "LAYFRZ");
    }

    [TestMethod]
    public void LayerCommandNames_IncludesLayvpiForLegacyLispCleanup()
    {
        CollectionAssert.Contains(CadNativeLayerCommandRepair.LayerCommandNames, "LAYVPI");
    }
}
