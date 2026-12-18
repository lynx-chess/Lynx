using NLog;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Lynx;

#pragma warning disable IDE1006 // Naming Styles
internal sealed record WeatherFactoryOutput<T>(T value, T min_value, T max_value, double step);
#pragma warning restore IDE1006 // Naming Styles

[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
internal sealed class SPSAAttribute<T> : Attribute
    where T : INumberBase<T>, IMultiplyOperators<T, T, T>, IConvertible, IParsable<T>, ISpanParsable<T>, IDivisionOperators<T, T, T>, IMinMaxValue<T>
{
#pragma warning disable S2743 // Static fields should not be used in generic types
#pragma warning disable RCS1158 // Static member in generic type should use a type parameter
    internal static readonly JsonSerializerOptions _jsonSerializerOptions = new() { TypeInfoResolver = EngineSettingsJsonSerializerContext.Default };
#pragma warning restore RCS1158 // Static member in generic type should use a type parameter
#pragma warning restore S2743 // Static fields should not be used in generic types

    /// <summary>
    /// As in step (c_end) = (max - min) / <see cref="RangeToStepDivisor"/>
    /// </summary>
    private const double RangeToStepDivisor = 20;

    private const double IntMinStep = 0.5;

    public T MinValue { get; }
    public T MaxValue { get; }
    public double Step { get; }
    public bool Enabled { get; }

    public SPSAAttribute(bool enabled)
        : this(T.MinValue, T.MaxValue, default, enabled)
    {
    }

    /// <summary>
    /// Step derived from the range, see <see cref="CalculateStep(T, T)"/>
    /// </summary>
    public SPSAAttribute(T minValue, T maxValue, bool enabled = true)
        : this(minValue, maxValue, CalculateStep(minValue, maxValue), enabled)
    {
    }

    public SPSAAttribute(T minValue, T maxValue, double step, bool enabled = true)
    {
        if (typeof(T) == typeof(double))
        {
            minValue = ScaleDouble(minValue);
            maxValue = ScaleDouble(maxValue);
            step = SPSAAttributeHelpers.ScaleDouble(step);
        }

        MinValue = minValue;
        MaxValue = maxValue;
        Step = step;
        Enabled = enabled;
    }

    internal static double CalculateStep(T minValue, T maxValue) =>
        double.CreateChecked(maxValue - minValue) / RangeToStepDivisor;

#pragma warning disable RCS1158 // Static member in generic type should use a type parameter
    /// <summary>
    /// Calculation recommented by Kieren: r_end increases when c_end is very low
    /// </summary>
    internal static double CalculateREnd(double step, double baseREnd)
    {
        return step > 0 && step < IntMinStep
            ? baseREnd * (IntMinStep / step)
            : baseREnd;
    }
#pragma warning restore RCS1158 // Static member in generic type should use a type parameter

    public string ToOBString(PropertyInfo property)
    {
        T val = GetPropertyValue(property);
        var rEnd = CalculateREnd(Step, Configuration.EngineSettings.SPSA_OB_R_end);

        return $"{property.Name}, int, {val}, {MinValue}, {MaxValue}, {Step}, {rEnd}";
    }

    internal static T GetPropertyValue(PropertyInfo property)
    {
        T val = (T)property.GetValue(Configuration.EngineSettings)!;

        if (typeof(T) == typeof(double))
        {
            val = ScaleDouble(val);
        }

        return val;
    }

    private static T ScaleDouble(T value) =>
        T.CreateChecked(SPSAAttributeHelpers.ScaleDouble(double.CreateChecked(value)));

    public string ToOBPrettyString(PropertyInfo property)
    {
        T val = GetPropertyValue(property);
        var percentage = 100 * (Step / double.Parse((MaxValue - MinValue).ToString()!));
        var rEnd = CalculateREnd(Step, Configuration.EngineSettings.SPSA_OB_R_end);

        return $"{property.Name,-35} {"int",-5} {val,-5} {MinValue,-5} {MaxValue,-5} {Step,-5} {$"{percentage:F2}%",-8}{rEnd,-5}";
    }

    public KeyValuePair<string, JsonNode?> ToWeatherFactoryString(PropertyInfo property)
    {
        T val = GetPropertyValue(property);

        var typeInfo = (JsonTypeInfo<WeatherFactoryOutput<T>>)_jsonSerializerOptions.GetTypeInfo(typeof(WeatherFactoryOutput<T>));

        return KeyValuePair.Create(
            property.Name,
            JsonSerializer.SerializeToNode(
                new WeatherFactoryOutput<T>(val, MinValue, MaxValue, Step),
                typeInfo));
    }
}

public static class SPSAAttributeHelpers
{
    private const string PropertyHasMoreThanOne = "Property {0} has more than one [{1}]";
    private const string PropertyHasAnUnsupportedType = "Property {0} has a [{1}] defined with unsupported type <{2}>";
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    private const int DoubleScale = 100;

    private const int ScaledDoubleDecimals = 2;

    /// <summary>
    /// x <see cref="DoubleScale"/>, rounded to <see cref="ScaledDoubleDecimals"/> decimals.
    /// Reverted by <see cref="UnscaleDouble(double)"/>
    /// </summary>
    internal static double ScaleDouble(double value) => Math.Round(value * DoubleScale, ScaledDoubleDecimals);

    internal static double UnscaleDouble(double value) => value / DoubleScale;

    public static IEnumerable<string> GenerateOpenBenchStrings()
    {
        foreach (var property in typeof(EngineSettings).GetProperties())
        {
            var genericType = typeof(SPSAAttribute<>);
            var spsaArray = property.GetCustomAttributes(genericType).ToArray();
            var count = spsaArray.Length;

            if (count > 1)
            {
                _logger.Warn(PropertyHasMoreThanOne, property.Name, genericType.Name);
            }

            if (count == 0)
            {
                continue;
            }

            var genericSpsa = spsaArray[0];
            if (genericSpsa is SPSAAttribute<int> intSpsa)
            {
                if (intSpsa.Enabled)
                {
                    yield return intSpsa.ToOBString(property);
                }
            }
            else if (genericSpsa is SPSAAttribute<double> doubleSpsa)
            {
                if (doubleSpsa.Enabled)
                {
                    yield return doubleSpsa.ToOBString(property);
                }
            }
            else
            {
                _logger.Error(PropertyHasAnUnsupportedType, property.Name, genericSpsa);
            }
        }
    }

    public static IEnumerable<string> GenerateOpenBenchPrettyStrings()
    {
        foreach (var property in typeof(EngineSettings).GetProperties())
        {
            var genericType = typeof(SPSAAttribute<>);
            var spsaArray = property.GetCustomAttributes(genericType).ToArray();
            var count = spsaArray.Length;

            if (count > 1)
            {
                _logger.Warn(PropertyHasMoreThanOne, property.Name, genericType.Name);
            }

            if (count == 0)
            {
                continue;
            }

            var genericSpsa = spsaArray[0];
            if (genericSpsa is SPSAAttribute<int> intSpsa)
            {
                if (intSpsa.Enabled)
                {
                    yield return intSpsa.ToOBPrettyString(property);
                }
            }
            else if (genericSpsa is SPSAAttribute<double> doubleSpsa)
            {
                if (doubleSpsa.Enabled)
                {
                    yield return doubleSpsa.ToOBPrettyString(property);
                }
            }
            else
            {
                _logger.Error(PropertyHasAnUnsupportedType, property.Name, genericSpsa);
            }
        }
    }

    public static IEnumerable<KeyValuePair<string, JsonNode?>> GenerateWeatherFactoryStrings()
    {
        foreach (var property in typeof(EngineSettings).GetProperties())
        {
            var genericType = typeof(SPSAAttribute<>);
            var spsaArray = property.GetCustomAttributes(genericType).ToArray();
            var count = spsaArray.Length;

            if (count > 1)
            {
                _logger.Warn(PropertyHasMoreThanOne, property.Name, genericType.Name);
            }

            if (count == 0)
            {
                continue;
            }

            var genericSpsa = spsaArray[0];
            if (genericSpsa is SPSAAttribute<int> intSpsa)
            {
                if (intSpsa.Enabled)
                {
                    yield return intSpsa.ToWeatherFactoryString(property);
                }
            }
            else if (genericSpsa is SPSAAttribute<double> doubleSpsa)
            {
                if (doubleSpsa.Enabled)
                {
                    yield return doubleSpsa.ToWeatherFactoryString(property);
                }
            }
            else
            {
                _logger.Error(PropertyHasAnUnsupportedType, property.Name, genericSpsa);
            }
        }
    }

    public static IEnumerable<string> GenerateOptionStrings()
    {
        foreach (var property in typeof(EngineSettings).GetProperties())
        {
            var genericType = typeof(SPSAAttribute<>);
            var spsaArray = property.GetCustomAttributes(genericType).ToArray();
            var count = spsaArray.Length;

            if (count > 1)
            {
                _logger.Warn(PropertyHasMoreThanOne, property.Name, genericType.Name);
            }

            if (count == 0)
            {
                continue;
            }

            var genericSpsa = spsaArray[0];
            if (genericSpsa is SPSAAttribute<int> intSpsa)
            {
                int val = SPSAAttribute<int>.GetPropertyValue(property);

                yield return $"option name {property.Name} type spin default {val} min {intSpsa.MinValue} max {intSpsa.MaxValue}";
            }
            else if (genericSpsa is SPSAAttribute<double> doubleSpsa)
            {
                int val = (int)SPSAAttribute<double>.GetPropertyValue(property);

                yield return $"option name {property.Name} type spin default {val} min {doubleSpsa.MinValue} max {doubleSpsa.MaxValue}";
            }
            else
            {
                _logger.Error(PropertyHasAnUnsupportedType, property.Name, genericSpsa);
            }
        }
    }

    internal static bool ParseUCIOption(ReadOnlySpan<char> command, Span<Range> commandItems, ReadOnlySpan<char> firstWord, int length)
    {
        foreach (var property in typeof(EngineSettings).GetProperties())
        {
            if (!firstWord.Equals(property.Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var genericType = typeof(SPSAAttribute<>);
            var spsaArray = property.GetCustomAttributes(genericType).ToArray();
            var count = spsaArray.Length;

            if (count > 1)
            {
                _logger.Warn(PropertyHasMoreThanOne, property.Name, genericType.Name);
            }

            if (count == 0)
            {
                continue;
            }

            var genericSpsa = spsaArray[0];
            if (genericSpsa is SPSAAttribute<int>)
            {
                if (length > 4 && int.TryParse(command[commandItems[4]], out var value))
                {
                    property.SetValue(Configuration.EngineSettings, value);
                    RefreshSettingsDependentTables();

                    return true;
                }
            }
            else if (genericSpsa is SPSAAttribute<double>)
            {
                if (length > 4 && double.TryParse(command[commandItems[4]], out var value))
                {
                    property.SetValue(Configuration.EngineSettings, UnscaleDouble(value));
                    RefreshSettingsDependentTables();

                    return true;
                }
            }
            else
            {
                _logger.Error(PropertyHasAnUnsupportedType, property.Name, genericSpsa);
            }
        }

        return false;
    }

    /// <summary>
    /// Some params are used to build static tables, so those tables need to be rebuilt if the params change
    /// </summary>
    private static void RefreshSettingsDependentTables()
    {
        SearchTablesPinned.Refresh();
        ZobristTable.Refresh50mrTable();
    }
}
