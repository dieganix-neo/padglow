using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PadGlow;

public partial class MainWindow : Window
{
    private readonly ControllerChoice disconnected = new(null, "No controller connected");
    private readonly ControllerChoice preview = new(null, "Preview only");
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly SolidColorBrush light = new();
    private readonly string profilePath;
    private List<ControllerChoice> choices = [];
    private HidConnection? connection;
    private HidConnection? writing;
    private Rgb colour = new(173, 140, 255);
    private Rgb? sent;
    private Rgb? drawn;
    private LightEffect mode;
    private double phase;
    private double lastTime;
    private double nextScan;
    private double retryAfter;
    private bool scanned, scanning, replacingChoices, syncing, ready, closing;

    public MainWindow() : this(DefaultProfile.UserPath) { }

    internal MainWindow(string profilePath)
    {
        this.profilePath = profilePath;
        InitializeComponent();
        ControllerPicker.ItemsSource = new[] { disconnected };
        ControllerPicker.SelectedIndex = 0;
        Lightbar.Stroke = light;
        FrameSwatch.Fill = light;
        ready = true;
        SetColour(colour, updatePicker: true);
        ApplySavedProfile();
        UpdateSettings();
        Draw(Lighting.Frame(mode, colour, Brightness.Value / 100, phase));
        timer.Tick += Tick;
    }

    private void ApplySavedProfile()
    {
        if (DefaultProfile.Load(profilePath) is not { } profile || !Rgb.TryParse(profile.Colour, out var savedColour))
            return;

        SetColour(savedColour, updatePicker: true);
        Brightness.Value = profile.Brightness;
        Speed.Value = profile.CycleTime * 10;
        var button = profile.Effect switch
        {
            LightEffect.Rainbow => RainbowMode,
            LightEffect.Fade => FadeMode,
            LightEffect.Off => OffMode,
            _ => SolidMode
        };
        button.IsChecked = true;
        ProfileStatus.Text = $"Default profile · {profile.Effect}";
    }

    private void SaveDefaultClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            new DefaultProfile(mode, colour.Hex, Brightness.Value, Speed.Value / 10).Save(profilePath);
            ProfileStatus.Text = $"{mode} saved as default";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ProfileStatus.Text = "Couldn’t save the default profile. Try again.";
        }
    }

    private void WindowLoaded(object sender, RoutedEventArgs e)
    {
        lastTime = clock.Elapsed.TotalSeconds;
        timer.Start();
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        closing = true;
        timer.Stop();
        ReplaceConnection(null);
    }

    private async void Tick(object? sender, EventArgs e)
    {
        var now = clock.Elapsed.TotalSeconds;
        phase = (phase + (now - lastTime) / (Speed.Value / 10)) % 1;
        lastTime = now;
        var frame = Lighting.Frame(mode, colour, Brightness.Value / 100, phase);
        Draw(frame);

        if (!scanning && now >= nextScan)
            _ = ScanAsync();
        if (writing is not null || connection is null || now < retryAfter)
            return;

        var current = connection;
        writing = current;
        try
        {
            await current.SendAsync(frame, sent != frame);
            if (ReferenceEquals(current, connection))
            {
                if (sent is null)
                    SetStatus("Controller active", "Changes are sent to the selected controller.", "#8FF2C6");
                sent = frame;
            }
        }
        catch (Exception error) when (error is IOException or Win32Exception or OperationCanceledException
            or UnauthorizedAccessException)
        {
            if (ReferenceEquals(current, connection))
            {
                var selected = ControllerPicker.SelectedItem as ControllerChoice;
                ReplaceConnection(selected?.Device);
                retryAfter = clock.Elapsed.TotalSeconds + 3;
                SetStatus("Output unavailable", "Reconnect the controller or close games and controller tools that may be using it.", "#FFD18B");
            }
        }
        finally
        {
            writing = null;
            if (!ReferenceEquals(current, connection))
                current.Dispose();
        }
    }

    private void Draw(Rgb frame)
    {
        if (drawn == frame)
            return;

        drawn = frame;
        var display = frame.Color;
        var power = Math.Max(frame.R, Math.Max(frame.G, frame.B)) / 255.0;
        light.Color = display;
        LightGlow.Color = display;
        LightGlow.Opacity = Math.Sqrt(power) * 0.95;
        AuraColour.Color = Color.FromArgb((byte)(power * 100), frame.R, frame.G, frame.B);
        AuraClear.Color = Color.FromArgb(0, frame.R, frame.G, frame.B);
        FrameHex.Text = frame.Hex;
    }

    private void EffectChanged(object sender, RoutedEventArgs e)
    {
        if (!ready || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out LightEffect effect))
            return;

        mode = effect;
        phase = 0;
        UpdateSettings();
    }

    private void SettingsChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ready)
            UpdateSettings();
    }

    private void UpdateSettings()
    {
        BrightnessLabel.Text = $"{Brightness.Value:0}%";
        SpeedLabel.Text = $"{Speed.Value / 10:0.0} s";
        Brightness.IsEnabled = mode != LightEffect.Off;
        Speed.IsEnabled = mode is LightEffect.Rainbow or LightEffect.Fade;
    }

    private void ColourChanged(object sender, RoutedEventArgs e)
    {
        if (!ready || syncing)
            return;

        var hue = Hue.Value / 360;
        Field.Set(hue, Field.Saturation, Field.Value);
        SetColour(Rgb.FromHsv(hue, Field.Saturation, Field.Value), updatePicker: false);
    }

    private void HexChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready || syncing)
            return;

        var valid = Rgb.TryParse(HexBox.Text, out var parsed);
        HexBox.Foreground = valid ? Brushes.White : new SolidColorBrush(Color.FromRgb(255, 166, 176));
        if (valid)
            SetColour(parsed, updatePicker: true, updateText: false);
    }

    private void HexLostFocus(object sender, KeyboardFocusChangedEventArgs e) => SetColour(colour, updatePicker: false);

    private void HexKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            SetColour(colour, updatePicker: false);
            e.Handled = true;
        }
    }

    private void SetColour(Rgb selected, bool updatePicker, bool updateText = true)
    {
        syncing = true;
        colour = selected;
        ColourSwatch.Fill = new SolidColorBrush(colour.Color);
        if (updateText)
        {
            HexBox.Text = colour.Hex;
            HexBox.Foreground = Brushes.White;
        }

        if (updatePicker)
        {
            var (hue, saturation, value) = selected.ToHsv();
            if (saturation > 0)
                Hue.Value = hue * 360;
            Field.Set(Hue.Value / 360, saturation, value);
        }

        syncing = false;
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e)
    {
        retryAfter = 0;
        await ScanAsync();
    }

    private async Task ScanAsync()
    {
        if (scanning)
            return;
        scanning = true;
        try
        {
            var found = await Task.Run(NativeHid.FindControllers);
            if (closing)
                return;
            var entries = found.OrderBy(device => device.Label, StringComparer.Ordinal)
                .ThenBy(device => device.Path, StringComparer.OrdinalIgnoreCase)
                .Select(device => new ControllerChoice(device, device.Label)).ToList();
            if (scanned && choices.SequenceEqual(entries))
                return;

            var previous = ControllerPicker.SelectedItem as ControllerChoice;
            var current = previous?.Device;
            scanned = true;
            choices = entries;
            var next = entries.Count == 0 ? disconnected : previous == preview ? preview
                : entries.FirstOrDefault(item => item.Device == current) ?? entries[0];
            replacingChoices = true;
            ControllerPicker.ItemsSource = entries.Count == 0 ? new[] { disconnected } : entries
                .Append(preview).ToArray();
            ControllerPicker.SelectedItem = next;
            replacingChoices = false;

            if (current != next.Device || previous != next || next == disconnected)
                ApplySelection(next.Device);
        }
        catch (IOException)
        {
            if (!closing)
                SetStatus("Scan unavailable", "Click Refresh to scan for controllers again.", "#FFD18B");
        }
        finally
        {
            scanning = false;
            nextScan = clock.Elapsed.TotalSeconds + 2;
        }
    }

    private void ControllerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready && !replacingChoices)
            ApplySelection((ControllerPicker.SelectedItem as ControllerChoice)?.Device);
    }

    private void ApplySelection(Controller? device)
    {
        ReplaceConnection(device);
        retryAfter = 0;
        if (device is null)
        {
            var hint = choices.Count == 0 ? "Connect a controller over USB or Bluetooth."
                : "Select a controller to send it this effect.";
            SetStatus("Preview mode", hint, "#91A2E2");
        }
        else
            SetStatus("Connecting", $"Opening {device.Name} over {(device.Bluetooth ? "Bluetooth" : "USB")}.", "#9DDCFF");
    }

    private void ReplaceConnection(Controller? device)
    {
        if (!ReferenceEquals(connection, writing))
            connection?.Dispose();
        connection = device is null ? null : new HidConnection(device);
        sent = null;
    }

    private void SetStatus(string status, string detail, string colourHex)
    {
        HeaderStatus.Text = status;
        DeviceHint.Text = detail;
        if (Rgb.TryParse(colourHex, out var indicator))
            StatusDot.Fill = new SolidColorBrush(indicator.Color);
    }

    internal void VerifyControls()
    {
        HexBox.Text = "#FF0004";
        if (colour != new Rgb(255, 0, 4))
            throw new InvalidOperationException("Hex input did not update the selected colour.");
        RainbowMode.IsChecked = true;
        if (mode != LightEffect.Rainbow || !Speed.IsEnabled)
            throw new InvalidOperationException("Rainbow mode did not enable cycle time.");
        FadeMode.IsChecked = true;
        if (mode != LightEffect.Fade)
            throw new InvalidOperationException("Fade mode was not selected.");
        OffMode.IsChecked = true;
        if (mode != LightEffect.Off || Brightness.IsEnabled)
            throw new InvalidOperationException("Off mode did not disable brightness.");
        SolidMode.IsChecked = true;
        Brightness.Value = 50;
        if (mode != LightEffect.Solid || BrightnessLabel.Text != "50%")
            throw new InvalidOperationException("Solid mode or the brightness slider did not update.");
        Brightness.Value = 100;
        SetColour(new Rgb(173, 140, 255), updatePicker: true);
        Draw(colour);
    }

    internal void VerifySavedRainbow()
    {
        RainbowMode.IsChecked = true;
        Brightness.Value = 72;
        Speed.Value = 35;
        SaveDefaultButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (ProfileStatus.Text != "Rainbow saved as default")
            throw new InvalidOperationException("The Rainbow profile was not saved.");

        var restarted = new MainWindow(profilePath);
        if (restarted.mode != LightEffect.Rainbow || restarted.RainbowMode.IsChecked != true ||
            restarted.Brightness.Value != 72 || restarted.Speed.Value != 35 || restarted.colour != colour)
            throw new InvalidOperationException("The saved Rainbow profile was not restored.");

        RainbowMode.IsChecked = true;
        Draw(Lighting.Frame(mode, colour, Brightness.Value / 100, 0.55));
    }

    private sealed record ControllerChoice(Controller? Device, string Label);
}
