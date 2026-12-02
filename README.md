# PadGlow

PadGlow is a portable Windows app for controlling the RGB lightbar on Sony DualSense (PS5), DualSense Edge, and DualShock 4 (PS4) controllers over USB or Bluetooth.

![PadGlow showing the lightbar preview, liquid-glass effect buttons, colour picker, and animation controls](preview.png)

1. Download the Windows x64 ZIP from [GitHub Releases](https://github.com/dieganix-neo/padglow/releases/latest).
2. Extract the ZIP and open `PadGlow.exe` on a 64-bit Windows 10 or 11 PC.
3. Connect a controller with a USB data cable or pair it in Windows Bluetooth settings. Select the controller in PadGlow and choose an effect.

**Solid** uses the chosen colour. **Rainbow** cycles through hues. **Fade** gradually dims the chosen colour and brings it back. **Off** sends black to the lightbar. Use the colour square, hue slider, or hex field to pick a colour. Brightness applies to all lit effects, and Cycle time controls the length of one animation loop.

To keep Rainbow as your default, choose **Rainbow**, set the brightness and cycle time, and click **Save as default**. PadGlow loads the profile from `%LOCALAPPDATA%\PadGlow\default-profile.json` when it starts. While the app is open, reconnecting a controller reapplies the current effect. Choose **Save as default** again when you want a different startup profile.

The preview also works with no controller connected. Keep PadGlow open to run an animation. If another game or controller tool overrides the lightbar, close it and click **Refresh**. The portable executable is unsigned.

## Build from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), then run:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None
```

The executable is under `bin/Release/net10.0-windows/win-x64/publish`. It bundles the .NET runtime. The app can run its effect, HID packet, enumeration, and WPF control checks with `PadGlow.exe --self-test preview.png`. Check the process exit code if running it from a script.

The HID report layouts were checked against the [Linux PlayStation driver](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c) and [SDL’s PlayStation HID implementation](https://github.com/libsdl-org/SDL/tree/main/src/joystick/hidapi). Windows accepted output writes to a connected DualSense over Bluetooth. USB, DualShock 4, and DualSense Edge are covered by the report checks and still need physical testing.
