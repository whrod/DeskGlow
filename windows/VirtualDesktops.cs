using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DeskGlow;

internal static class VirtualDesktops
{
    private const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    private static readonly SemaphoreSlim Switching = new(1, 1);

    // Use Explorer's ordered desktop IDs rather than assuming the current desktop.
    private static (Guid[] Ids, Guid Current) Read()
    {
        using var root = Registry.CurrentUser.OpenSubKey(RegistryPath);
        var bytes = root?.GetValue("VirtualDesktopIDs") as byte[];
        using var session = Registry.CurrentUser.OpenSubKey(
            $@"Software\Microsoft\Windows\CurrentVersion\Explorer\SessionInfo\{System.Diagnostics.Process.GetCurrentProcess().SessionId}\VirtualDesktops");
        var current = root?.GetValue("CurrentVirtualDesktop") as byte[]
            ?? session?.GetValue("CurrentVirtualDesktop") as byte[];
        if (bytes is null || bytes.Length == 0 || bytes.Length % 16 != 0 || current?.Length != 16)
            throw new InvalidOperationException("Cannot read Explorer desktops.");
        var ids = Enumerable.Range(0, bytes.Length / 16)
            .Select(index => new Guid(bytes.AsSpan(index * 16, 16))).ToArray();
        return (ids, new Guid(current));
    }

    internal static async Task<int> SwitchAsync(int number)
    {
        if (!await Switching.WaitAsync(0)) return 409;
        try
        {
            var initial = Read();
            if (number < 1 || number > initial.Ids.Length) return 422;
            var target = initial.Ids[number - 1];
            for (var attempt = 0; attempt < initial.Ids.Length + 2; attempt++)
            {
                var state = Read();
                if (state.Current == target) return 204;
                var from = Array.IndexOf(state.Ids, state.Current);
                var to = Array.IndexOf(state.Ids, target);
                if (from < 0 || to < 0) return 422;
                var next = state.Ids[from + Math.Sign(to - from)];
                var arrow = (ushort)(to > from ? 0x27 : 0x25);
                Input[] input = [Key(0x5B), Key(0x11), Key(arrow), Key(arrow, 2), Key(0x11, 2), Key(0x5B, 2)];
                if (SendInput((uint)input.Length, input, Marshal.SizeOf<Input>()) != input.Length) return 422;
                var arrived = false;
                for (var poll = 0; poll < 30; poll++)
                {
                    await Task.Delay(50);
                    if (Read().Current != next) continue;
                    arrived = true;
                    break;
                }
                if (!arrived) return 422;
                await Task.Delay(250);
            }
            return Read().Current == target ? 204 : 422;
        }
        catch (Exception error) when (error is InvalidOperationException or System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return 422;
        }
        finally { Switching.Release(); }
    }

    private static Input Key(ushort key, uint flags = 0) => new()
    {
        Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = key, Flags = flags } }
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort Key, Scan; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
}
