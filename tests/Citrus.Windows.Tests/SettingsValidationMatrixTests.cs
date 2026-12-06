using System.IO;
using Citrus.Core;

namespace Citrus.Windows.Tests;

public sealed class SettingsValidationMatrixTests
{
    public static IEnumerable<object[]> AllValidKeyPermutations()
    {
        OperationMode[] modes = [OperationMode.Convert, OperationMode.Tools, OperationMode.Actions];
        foreach (var shift in modes)
            foreach (var alt in modes)
                foreach (var ctrl in modes)
                    if (shift != alt && alt != ctrl && shift != ctrl)
                        yield return [shift, alt, ctrl];
    }

    [Theory]
    [MemberData(nameof(AllValidKeyPermutations))]
    public void All_six_distinct_key_permutations_validate_and_remap(OperationMode shift, OperationMode alt, OperationMode ctrl)
    {
        var settings = new CitrusSettings { ShiftMode = shift, AltMode = alt, ControlMode = ctrl };
        settings.Validate();
        Assert.Equal(shift, settings.Remap(OperationMode.Convert));
        Assert.Equal(alt, settings.Remap(OperationMode.Tools));
        Assert.Equal(ctrl, settings.Remap(OperationMode.Actions));
    }

    [Theory]
    [InlineData(ThemeChoice.System)]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void All_defined_themes_validate(ThemeChoice theme)
    {
        var settings = new CitrusSettings { Theme = theme };
        settings.Validate();
    }

    [Theory]
    [InlineData(OperationMode.Convert, OperationMode.Convert, OperationMode.Actions)]
    [InlineData(OperationMode.Convert, OperationMode.Tools, OperationMode.Convert)]
    [InlineData(OperationMode.Convert, OperationMode.Tools, OperationMode.Tools)]
    [InlineData(OperationMode.Actions, OperationMode.Actions, OperationMode.Actions)]
    public void Duplicate_key_assignments_are_rejected(OperationMode shift, OperationMode alt, OperationMode ctrl)
    {
        var settings = new CitrusSettings { ShiftMode = shift, AltMode = alt, ControlMode = ctrl };
        Assert.Throws<ArgumentException>(() => settings.Validate());
    }

    [Fact]
    public void Undefined_enum_values_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => new CitrusSettings { Theme = (ThemeChoice)99 }.Validate());
        Assert.Throws<ArgumentException>(() => new CitrusSettings { ShiftMode = (OperationMode)99 }.Validate());
        Assert.Throws<ArgumentException>(() => new CitrusSettings { AltMode = (OperationMode)(-1) }.Validate());
        Assert.Throws<ArgumentException>(() => new CitrusSettings { ControlMode = (OperationMode)42 }.Validate());
    }

    [Fact]
    public void Settings_store_falls_back_to_defaults_when_persisted_values_are_invalid()
    {
        string dir = Path.Combine(Path.GetTempPath(), "citrus-settings-matrix-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SettingsStore(dir);
            File.WriteAllText(store.FilePath, "{\"Theme\": 999, \"ShiftMode\": 0, \"AltMode\": 0, \"ControlMode\": 0}");
            var loaded = store.Load();
            Assert.Equal(new CitrusSettings(), loaded);
            Assert.NotNull(store.LoadWarning);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
