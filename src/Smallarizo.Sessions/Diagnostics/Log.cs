namespace Smallarizo.Sessions;

static class Log
{
    public static void Write(string message)
    {
        try
        {
            Storage.AppLog.Write(message);
        }
        catch (Exception)
        {
        }
    }
}
