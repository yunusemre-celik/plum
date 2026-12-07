using System.Windows.Forms;

namespace LiteWall.App;

internal static class Program
{
    private const string SingleInstanceMutexName = "Global\\LiteWall_SingleInstance";
    private const string ShowLibraryEventName = "LiteWall_ShowLibraryEvent";

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var singleInstanceMutex = new Mutex(
            initiallyOwned: true,
            name: SingleInstanceMutexName,
            createdNew: out bool createdNew);

        using var showLibraryEvent = new EventWaitHandle(
            initialState: false,
            mode: EventResetMode.AutoReset,
            name: ShowLibraryEventName);

        if (!createdNew)
        {
            showLibraryEvent.Set();
            return;
        }

        try
        {
            using var context = new TrayApplicationContext(showLibraryEvent);
            Application.Run(context);
        }
        finally
        {
            try
            {
                singleInstanceMutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }
        }
    }
}
