using System.Runtime.InteropServices;

namespace QuotaPulse.Core.SystemInfo;

public static class FullScreenDetector
{
    private const int QunsBusy = 2;
    private const int QunsRunningD3dFullScreen = 3;
    private const int QunsPresentationMode = 4;

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int pquns);

    // API Shell de Windows -> consulta si otra app ocupa pantalla completa o presentación -> protege foco del usuario
    public static bool IsFullScreenOrBusy()
    {
        try
        {
            var hr = SHQueryUserNotificationState(out var state);
            if (hr != 0)
            {
                return false;
            }

            return state is QunsBusy or QunsRunningD3dFullScreen or QunsPresentationMode;
        }
        catch
        {
            return false;
        }
    }
}
