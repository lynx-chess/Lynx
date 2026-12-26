using NUnit.Framework;
using System.Reflection;

namespace Lynx.Test;

public class SPSAAttributeTest
{
    private const double Tolerance = 1e-6;

    [TestCase(0, 12, 0.6)]
    [TestCase(25, 300, 13.75)]
    [TestCase(-3012, 0, 150.6)]
    public void CalculateStep(int min, int max, double expectedStep)
    {
        Assert.AreEqual(expectedStep, SPSAAttribute<int>.CalculateStep(min, max), Tolerance);
    }

    [TestCase(2.5, 0.002, 0.002)]
    [TestCase(0.5, 0.002, 0.002)]
    [TestCase(0.12, 0.002, 0.002 / 0.24)]
    [TestCase(0.1, 0.002, 0.01)]
    [TestCase(0.1, 0.02, 0.1)]
    [TestCase(0, 0.02, 0.02)]
    public void CalculateREnd(double step, double baseREnd, double expectedREnd)
    {
        Assert.AreEqual(expectedREnd, SPSAAttribute<int>.CalculateREnd(step, baseREnd), Tolerance);
    }

    [TestCase(4.31, 431.0)]
    [TestCase(0.57, 57.0)]
    [TestCase(0.29, 29.0)]
    [TestCase(1.4, 140.0)]
    [TestCase(0.755, 75.5)]
    [TestCase(-0.57, -57.0)]
    public void ScaleDouble(double value, double expected)
    {
        Assert.AreEqual(expected, SPSAAttributeHelpers.ScaleDouble(value));
    }

    [TestCase(431.0, 4.31)]
    [TestCase(140.0, 1.4)]
    [TestCase(75.5, 0.755)]
    public void UnscaleDouble(double value, double expected)
    {
        Assert.AreEqual(expected, SPSAAttributeHelpers.UnscaleDouble(value));
    }

    /// <summary>
    /// Setting the printed (scaled) value via setoption gives back exactly the default one
    /// </summary>
    [Test]
    public void DoubleDefaultsRoundTrip()
    {
        var count = 0;

        Assert.Multiple(() =>
        {
            foreach (var property in typeof(EngineSettings).GetProperties())
            {
                if (property.GetCustomAttribute(typeof(SPSAAttribute<>)) is not SPSAAttribute<double>)
                {
                    continue;
                }

                ++count;
                var value = (double)property.GetValue(Configuration.EngineSettings)!;
                var scaledValue = SPSAAttribute<double>.GetPropertyValue(property);

                Assert.AreEqual(SPSAAttributeHelpers.ScaleDouble(value), scaledValue, property.Name);
                Assert.AreEqual(value, SPSAAttributeHelpers.UnscaleDouble(scaledValue), property.Name);
            }
        });

        Assert.Greater(count, 0);
    }

    [Test]
    public void ExplicitStep()
    {
        var intAttribute = new SPSAAttribute<int>(25, 300, 30);
        Assert.AreEqual(25, intAttribute.MinValue);
        Assert.AreEqual(300, intAttribute.MaxValue);
        Assert.AreEqual(30, intAttribute.Step, Tolerance);

        var doubleAttribute = new SPSAAttribute<double>(0.5, 2.5, 0.1);
        Assert.AreEqual(50, doubleAttribute.MinValue, Tolerance);
        Assert.AreEqual(250, doubleAttribute.MaxValue, Tolerance);
        Assert.AreEqual(10, doubleAttribute.Step, Tolerance);

        // Exact, no binary noise
        var noisyDoubleAttribute = new SPSAAttribute<double>(0.57, 4.31, 0.29);
        Assert.AreEqual(57.0, noisyDoubleAttribute.MinValue);
        Assert.AreEqual(431.0, noisyDoubleAttribute.MaxValue);
        Assert.AreEqual(29.0, noisyDoubleAttribute.Step);
    }

    [Test]
    public void AutomaticStep()
    {
        var intAttribute = new SPSAAttribute<int>(25, 300);
        Assert.IsTrue(intAttribute.Enabled);
        Assert.AreEqual(25, intAttribute.MinValue);
        Assert.AreEqual(300, intAttribute.MaxValue);
        Assert.AreEqual(13.75, intAttribute.Step, Tolerance);

        var doubleAttribute = new SPSAAttribute<double>(0.5, 2.5);
        Assert.AreEqual(50, doubleAttribute.MinValue, Tolerance);
        Assert.AreEqual(250, doubleAttribute.MaxValue, Tolerance);
        Assert.AreEqual(10, doubleAttribute.Step, Tolerance);

        Assert.IsFalse(new SPSAAttribute<int>(25, 300, enabled: false).Enabled);
    }

    [Test]
    public void OpenBenchString_REndScaledForSmallSteps()
    {
        var property = typeof(EngineSettings).GetProperty(nameof(EngineSettings.RFP_Quadratic))!;
        var value = SPSAAttribute<int>.GetPropertyValue(property);
        var baseREnd = Configuration.EngineSettings.SPSA_OB_R_end;

        // c_end = 0.1 < 0.5 -> R_end x 5
        var expectedREnd = SPSAAttribute<int>.CalculateREnd(0.1, baseREnd);
        Assert.AreEqual(5 * baseREnd, expectedREnd, Tolerance);
        Assert.AreEqual($"RFP_Quadratic, int, {value}, 0, 2, 0.1, {expectedREnd}", new SPSAAttribute<int>(0, 2).ToOBString(property));

        // c_end = 1 >= 0.5 -> R_end unchanged
        Assert.AreEqual($"RFP_Quadratic, int, {value}, 0, 20, 1, {baseREnd}", new SPSAAttribute<int>(0, 20).ToOBString(property));
    }

    [Test]
    public void AllEnabledEngineSettingsHaveValidRanges()
    {
        var count = 0;

        Assert.Multiple(() =>
        {
            foreach (var property in typeof(EngineSettings).GetProperties())
            {
                (double Min, double Max, double Step)? range = property.GetCustomAttribute(typeof(SPSAAttribute<>)) switch
                {
                    SPSAAttribute<int> intSpsa when intSpsa.Enabled => (intSpsa.MinValue, intSpsa.MaxValue, intSpsa.Step),
                    SPSAAttribute<double> doubleSpsa when doubleSpsa.Enabled => (doubleSpsa.MinValue, doubleSpsa.MaxValue, doubleSpsa.Step),
                    _ => null
                };

                if (range is null)
                {
                    continue;
                }

                ++count;
                Assert.Less(range.Value.Min, range.Value.Max, property.Name);
                Assert.Greater(range.Value.Step, 0, property.Name);
            }
        });

        Assert.Greater(count, 0);
    }
}
