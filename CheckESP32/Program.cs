using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CheckESP32;

internal static class Program
{
    private static readonly string[] KnownChips = { "CP210", "CH340" };
    private static readonly string[] KnownVids =
    {
        "VID_10C4", // Silicon Labs (CP210x)
        "VID_1A86", // QinHeng (CH340/CH341)
        "VID_303A", // Espressif (native USB on ESP32-S2/S3/C3/C6/H2)
        "VID_0403"  // FTDI (FT232 used on some dev boards)
    };

    private sealed record PnpDevice(
        string Name,
        string Caption,
        string DeviceId,
        string Manufacturer,
        string PnpClass,
        string Service);

    private static int Main()
    {
        List<PnpDevice> all;
        try
        {
            all = LoadAllPnpDevices();
        }
        catch (ManagementException ex)
        {
            Console.Error.WriteLine($"WMI error: {ex.Message}");
            Console.WriteLine("NOT_FOUND");
            return 1;
        }

        var matches = new List<object>();

        foreach (var device in all)
        {
            var haystack = $"{device.Name} {device.Caption}";

            string? chip = null;
            foreach (var c in KnownChips)
            {
                if (haystack.Contains(c, StringComparison.OrdinalIgnoreCase))
                {
                    chip = c;
                    break;
                }
            }

            if (chip is null)
            {
                foreach (var vid in KnownVids)
                {
                    if (device.DeviceId.Contains(vid, StringComparison.OrdinalIgnoreCase))
                    {
                        chip = VidLabel(vid);
                        break;
                    }
                }
            }

            if (chip is null) continue;

            var port = ExtractComPort(haystack);
            if (port is null) continue;

            var (warnings, suspicious) = AnalyzeSiblings(device.DeviceId, all);

            matches.Add(new
            {
                port,
                chip,
                name = device.Name,
                manufacturer = device.Manufacturer,
                deviceId = device.DeviceId,
                suspicious,
                warnings
            });
        }

        if (matches.Count == 0)
        {
            Console.WriteLine("NOT_FOUND");
            return 1;
        }

        var json = JsonSerializer.Serialize(
            new { count = matches.Count, devices = matches },
            new JsonSerializerOptions { WriteIndented = true });

        Console.WriteLine(json);
        return 0;
    }

    private static List<PnpDevice> LoadAllPnpDevices()
    {
        var list = new List<PnpDevice>();
        using var searcher = new ManagementObjectSearcher(
            "SELECT Name, Caption, DeviceID, Manufacturer, PNPClass, Service FROM Win32_PnPEntity");

        foreach (ManagementObject d in searcher.Get())
        {
            using (d)
            {
                list.Add(new PnpDevice(
                    (d["Name"] as string) ?? string.Empty,
                    (d["Caption"] as string) ?? string.Empty,
                    (d["DeviceID"] as string) ?? string.Empty,
                    (d["Manufacturer"] as string) ?? string.Empty,
                    (d["PNPClass"] as string) ?? string.Empty,
                    (d["Service"] as string) ?? string.Empty));
            }
        }

        return list;
    }

    private static (List<string> warnings, bool suspicious) AnalyzeSiblings(
        string deviceId, List<PnpDevice> all)
    {
        var warnings = new List<string>();

        var vidPid = ExtractVidPid(deviceId);
        if (vidPid is null) return (warnings, false);

        foreach (var sibling in all)
        {
            if (sibling.DeviceId.Equals(deviceId, StringComparison.OrdinalIgnoreCase)) continue;
            if (!sibling.DeviceId.Contains(vidPid, StringComparison.OrdinalIgnoreCase)) continue;

            var role = ClassifyRole(sibling);
            if (role is null) continue;

            warnings.Add($"{role}: {sibling.Name} [{sibling.PnpClass}/{sibling.Service}]");
        }

        return (warnings, warnings.Count > 0);
    }

    private static string? ClassifyRole(PnpDevice d)
    {
        var svc = d.Service.ToLowerInvariant();
        if (svc is "kbdhid") return "DANGEROUS_HID_KEYBOARD";
        if (svc is "mouhid") return "DANGEROUS_HID_MOUSE";
        if (d.PnpClass.Equals("HIDClass", StringComparison.OrdinalIgnoreCase))
            return "HID_INTERFACE";
        if (d.PnpClass.Equals("Keyboard", StringComparison.OrdinalIgnoreCase))
            return "DANGEROUS_HID_KEYBOARD";
        if (d.PnpClass.Equals("Mouse", StringComparison.OrdinalIgnoreCase))
            return "DANGEROUS_HID_MOUSE";
        if (d.PnpClass.Equals("DiskDrive", StringComparison.OrdinalIgnoreCase))
            return "MASS_STORAGE";
        if (d.PnpClass.Equals("Net", StringComparison.OrdinalIgnoreCase))
            return "NETWORK_ADAPTER";
        return null;
    }

    private static string? ExtractVidPid(string deviceId)
    {
        var m = Regex.Match(deviceId, @"VID_[0-9A-F]{4}&PID_[0-9A-F]{4}", RegexOptions.IgnoreCase);
        return m.Success ? m.Value : null;
    }

    private static string? ExtractComPort(string text)
    {
        var match = Regex.Match(text, @"\bCOM\d+\b", RegexOptions.IgnoreCase);
        return match.Success ? match.Value.ToUpperInvariant() : null;
    }

    private static string VidLabel(string vid) => vid switch
    {
        "VID_10C4" => "CP210x",
        "VID_1A86" => "CH340",
        "VID_303A" => "ESP32-native-USB",
        "VID_0403" => "FTDI",
        _ => vid
    };
}
