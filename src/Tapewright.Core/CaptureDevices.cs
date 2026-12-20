using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;

namespace Tapewright.Core;

/// <summary>A device that Windows can capture from.</summary>
/// <param name="Name">The name people see.</param>
/// <param name="Id">What FFmpeg should be asked for. The same as the name, unless two devices share it.</param>
public sealed record CaptureDevice(string Name, string Id);

/// <summary>One control of a card's picture, such as brightness.</summary>
/// <param name="Index">Its DirectShow number.</param>
public sealed record CardControl(int Index, string Name, int Value, int Default, int Least, int Most);

/// <summary>What a card's driver says about itself. Anything it does not support is null.</summary>
public sealed record CardState
{
    /// <summary>Gets a value indicating whether the decoder has locked on to a signal.</summary>
    public bool? HasSignal { get; init; }

    /// <summary>Gets a value indicating whether the decoder allows for the unsteady timing of a VCR.</summary>
    public bool? IsVcrMode { get; init; }

    /// <summary>Gets the television standard, as a DirectShow number. 1 is NTSC M and 2 is NTSC of Japan.</summary>
    public int? Standard { get; init; }

    public int? Lines { get; init; }

    public IReadOnlyList<CardControl> Controls { get; init; } = [];

    /// <summary>Returns the picture controls in one line, to keep with a recording, or null if there are none.</summary>
    public string? Describe() => Controls.Count == 0 ? null
        : string.Join(", ", Controls.Select(c => c.Value == c.Default ? $"{c.Name} {c.Value}" : $"{c.Name} {c.Value} (usually {c.Default})"));
}

/// <summary>Finds capture devices and talks to their drivers.</summary>
public static class CaptureDevices
{
    private static readonly Guid VideoCategory = new("860BB310-5D01-11D0-BD3B-00A0C911CE86");
    private static readonly Guid AudioCategory = new("33D9A762-90C8-11D0-BD43-00A0C911CE86");
    private static readonly string[] ControlNames =
        ["Brightness", "Contrast", "Hue", "Saturation", "Sharpness", "Gamma", "Colour", "White balance", "Backlight", "Gain"];

    public static IReadOnlyList<CaptureDevice> Video() => OperatingSystem.IsWindows() ? List(VideoCategory) : [];

    public static IReadOnlyList<CaptureDevice> Sound() => OperatingSystem.IsWindows() ? List(AudioCategory) : [];

    /// <summary>Asks the driver of a video device about its state, or returns null if it cannot be asked.</summary>
    /// <param name="id">The <see cref="CaptureDevice.Id"/>.</param>
    public static CardState? Ask(string id) => OperatingSystem.IsWindows() ? With(id, Read) : null;

    /// <summary>Changes one control of a card's picture. Works while it plays. Returns whether the driver agreed.</summary>
    /// <param name="id">The <see cref="CaptureDevice.Id"/>.</param>
    /// <param name="control">Its <see cref="CardControl.Index"/>.</param>
    /// <param name="value">The new value.</param>
    public static bool Set(string id, int control, int value)
    {
        const int byHand = 2;
        return OperatingSystem.IsWindows() && With<bool?>(id, filter => filter is IAMVideoProcAmp amp && amp.Set(control, value, byHand) == 0) == true;
    }

    [SupportedOSPlatform("windows")]
    private static T? With<T>(string id, Func<object, T> act)
    {
        foreach ((CaptureDevice device, IMoniker moniker) in Find(VideoCategory))
        {
            if (device.Id != id)
            {
                continue;
            }

            object? filter = null;
            try
            {
                Guid wanted = new("56A86895-0AD4-11CE-B03A-0020AF0BA770"); // IBaseFilter.
                moniker.BindToObject(null!, null, ref wanted, out filter);
                return act(filter);
            }
            catch (Exception problem) when (problem is COMException or InvalidCastException or IOException or UnauthorizedAccessException)
            {
                return default;
            }
            finally
            {
                if (filter is not null)
                {
                    Marshal.FinalReleaseComObject(filter);
                }
            }
        }

        return default;
    }

    private static CardState Read(object filter)
    {
        var state = new CardState();
        if (filter is IAMAnalogVideoDecoder decoder)
        {
            state = state with
            {
                HasSignal = decoder.GetHorizontalLocked(out int locked) == 0 ? locked != 0 : null,
                IsVcrMode = decoder.GetVcrHorizontalLocking(out int vcr) == 0 ? vcr != 0 : null,
                Standard = decoder.GetFormat(out int standard) == 0 ? standard : null,
                Lines = decoder.GetNumberOfLines(out int lines) == 0 ? lines : null,
            };
        }

        if (filter is IAMVideoProcAmp amp)
        {
            var controls = new List<CardControl>();
            for (int i = 0; i < ControlNames.Length; i++)
            {
                if (amp.GetRange(i, out int least, out int most, out _, out int usual, out _) == 0 && amp.Get(i, out int value, out _) == 0)
                {
                    controls.Add(new CardControl(i, ControlNames[i], value, usual, least, most));
                }
            }

            state = state with { Controls = controls };
        }

        return state;
    }

    [SupportedOSPlatform("windows")]
    private static List<CaptureDevice> List(Guid category)
    {
        try
        {
            return [.. Find(category).Select(d => d.Device)];
        }
        catch (COMException)
        {
            return [];
        }
    }

    [SupportedOSPlatform("windows")]
    private static List<(CaptureDevice Device, IMoniker Moniker)> Find(Guid category)
    {
        var found = new List<(CaptureDevice Device, IMoniker Moniker)>();
        var maker = (ICreateDevEnum)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("62BE5D10-60EB-11D0-BD3B-00A0C911CE86"), true)!)!;
        if (maker.CreateClassEnumerator(ref category, out IEnumMoniker? all, 0) != 0 || all is null)
        {
            return found; // There are none.
        }

        var one = new IMoniker[1];
        while (all.Next(1, one, 0) == 0)
        {
            try
            {
                Guid bagId = typeof(IPropertyBag).GUID;
                one[0].BindToStorage(null!, null, ref bagId, out object bag);
                if (((IPropertyBag)bag).Read("FriendlyName", out object? name, 0) == 0 && name is string text)
                {
                    one[0].GetDisplayName(null!, null, out string path);

                    // FFmpeg knows devices by their name or by this path, with the colons replaced.
                    string id = text.Contains(':', StringComparison.Ordinal) || found.Exists(f => f.Device.Name == text)
                        ? path.Replace(':', '_') : text;
                    found.Add((new CaptureDevice(text, id), one[0]));
                }
            }
            catch (Exception problem) when (problem is COMException or IOException)
            {
                // This device cannot be read. Others may be fine.
            }
        }

        return found;
    }

    [ComImport, Guid("29840822-5B84-11D0-BD3B-00A0C911CE86"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICreateDevEnum
    {
        [PreserveSig]
        int CreateClassEnumerator(ref Guid category, out IEnumMoniker? devices, int flags);
    }

    [ComImport, Guid("55272A00-42CB-11CE-8135-00AA004BB851"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyBag
    {
        [PreserveSig]
        int Read([MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.Struct)] out object? value, nint log);
    }

    [ComImport, Guid("C6E13360-30AC-11D0-A18C-00A0C9118956"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAMVideoProcAmp
    {
        [PreserveSig]
        int GetRange(int property, out int least, out int most, out int step, out int usual, out int flags);

        [PreserveSig]
        int Set(int property, int value, int flags);

        [PreserveSig]
        int Get(int property, out int value, out int flags);
    }

    [ComImport, Guid("C6E13350-30AC-11D0-A18C-00A0C9118956"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAMAnalogVideoDecoder
    {
        [PreserveSig]
        int GetAvailableFormats(out int formats);

        [PreserveSig]
        int SetFormat(int format);

        [PreserveSig]
        int GetFormat(out int format);

        [PreserveSig]
        int GetHorizontalLocked(out int locked);

        [PreserveSig]
        int SetVcrHorizontalLocking(int on);

        [PreserveSig]
        int GetVcrHorizontalLocking(out int on);

        [PreserveSig]
        int GetNumberOfLines(out int lines);
    }
}
