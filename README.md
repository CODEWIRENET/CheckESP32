# CheckESP32

Detect ESP32 boards connected over USB on Windows and report the COM port,
chip family, and any HID / mass-storage interfaces that could indicate a
spoofing (BadUSB-style) device.

## What it does

Queries `Win32_PnPEntity` via WMI, matches known USB-serial vendor IDs and
chip names, extracts the `COMx` port, and inspects sibling interfaces sharing
the same VID/PID for keyboard / mouse / disk / network roles.

| VID | Adapter |
|-----|---------|
| `VID_10C4` | Silicon Labs CP210x |
| `VID_1A86` | QinHeng CH340/CH341 |
| `VID_303A` | Espressif native USB (S2/S3/C3/C6/H2) |
| `VID_0403` | FTDI FT232 |

## Build

```
dotnet build CheckESP32/CheckESP32.csproj -c Release
```

Output: `CheckESP32/bin/Release/net8.0-windows/CheckESP32.exe` (Windows-only —
uses WMI).

## Usage

```
CheckESP32.exe
```

On success (exit 0) it prints JSON:

```json
{
  "count": 1,
  "devices": [
    {
      "port": "COM5",
      "chip": "ESP32-native-USB",
      "name": "Seriel USB-enhed (COM5)",
      "manufacturer": "Microsoft",
      "deviceId": "USB\\VID_303A&PID_1001&MI_00\\...",
      "suspicious": false,
      "warnings": []
    }
  ]
}
```

If no ESP32 is found it prints `NOT_FOUND` and exits 1.

`suspicious` is `true` when a sibling interface on the same VID/PID looks like a
HID keyboard/mouse, mass storage, or network adapter — surfaced in `warnings`.

## Requirements

- .NET 8 SDK
- Windows (WMI dependency via `System.Management`)

## License

MIT — see [LICENSE](LICENSE).
