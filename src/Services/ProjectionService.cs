using System;
using System.Runtime.InteropServices;

namespace TahoeControlCenter.Services;

public enum ProjectionMode
{
    Internal = 1,
    Clone = 2,
    Extend = 4,
    External = 8
}

public sealed class ProjectionService
{
    private const uint QDC_DATABASE_CURRENT = 0x00000004;
    private const uint SDC_APPLY = 0x00000080;
    private const uint SDC_TOPOLOGY_INTERNAL = 0x00000001;
    private const uint SDC_TOPOLOGY_CLONE = 0x00000002;
    private const uint SDC_TOPOLOGY_EXTEND = 0x00000004;
    private const uint SDC_TOPOLOGY_EXTERNAL = 0x00000008;

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(
        uint flags,
        out uint numPathArrayElements,
        out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(
        uint flags,
        ref uint numPathArrayElements,
        [Out] byte[] pathArray,
        ref uint numModeInfoArrayElements,
        [Out] byte[] modeInfoArray,
        out uint currentTopologyId);

    [DllImport("user32.dll")]
    private static extern int SetDisplayConfig(
        uint numPathArrayElements,
        IntPtr pathArray,
        uint numModeInfoArrayElements,
        IntPtr modeInfoArray,
        uint flags);

    public ProjectionMode GetCurrentMode()
    {
        try
        {
            int err = GetDisplayConfigBufferSizes(QDC_DATABASE_CURRENT, out uint pathCount, out uint modeCount);
            if (err != 0 || pathCount == 0)
                return ProjectionMode.Internal;

            // DISPLAYCONFIG_PATH_INFO = 72 bytes, DISPLAYCONFIG_MODE_INFO = 64 bytes on x64
            var paths = new byte[pathCount * 72];
            var modes = new byte[modeCount * 64];
            err = QueryDisplayConfig(QDC_DATABASE_CURRENT, ref pathCount, paths, ref modeCount, modes, out uint topologyId);
            if (err == 0 && Enum.IsDefined(typeof(ProjectionMode), (int)topologyId))
                return (ProjectionMode)topologyId;
        }
        catch
        {
        }
        return ProjectionMode.Internal;
    }

    public bool SetMode(ProjectionMode mode)
    {
        uint flag = mode switch
        {
            ProjectionMode.Internal => SDC_TOPOLOGY_INTERNAL,
            ProjectionMode.Clone => SDC_TOPOLOGY_CLONE,
            ProjectionMode.Extend => SDC_TOPOLOGY_EXTEND,
            ProjectionMode.External => SDC_TOPOLOGY_EXTERNAL,
            _ => SDC_TOPOLOGY_INTERNAL
        };

        try
        {
            int res = SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, SDC_APPLY | flag);
            return res == 0;
        }
        catch
        {
            return false;
        }
    }
}
