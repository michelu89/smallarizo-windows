namespace Smallarizo.App;

public static class Log
{
    public static void Write(string message)
    {
        try
        {
            Smallarizo.Storage.AppLog.Write(message);
        }
        catch (Exception)
        {
        }
    }
}
