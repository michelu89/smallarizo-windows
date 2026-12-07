using System.Runtime.InteropServices;
using Microsoft.Win32;
using Smallarizo.Core;

namespace Smallarizo.Shell;

public static unsafe partial class MapiMail
{
    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public uint Reserved;
        public char* Subject;
        public char* NoteText;
        public char* MessageType;
        public char* DateReceived;
        public char* ConversationId;
        public uint Flags;
        public Recipient* Originator;
        public uint RecipientCount;
        public Recipient* Recipients;
        public uint FileCount;
        public FileDescription* Files;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Recipient
    {
        public uint Reserved;
        public uint RecipientClass;
        public char* Name;
        public char* Address;
        public uint EntryIdSize;
        public void* EntryId;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FileDescription
    {
        public uint Reserved;
        public uint Flags;
        public uint Position;
        public char* PathName;
        public char* FileName;
        public void* FileType;
    }

    const uint LogonUi = 0x1;
    const uint Dialog = 0x8;
    const uint UserAbort = 1;
    const uint RecipientTo = 1;

    [LibraryImport("mapi32.dll", EntryPoint = "MAPISendMailW")]
    private static partial uint SendMail(nint session, nint parent, Message* message, uint flags, uint reserved);

    public static bool IsAvailable()
    {
        static string? DefaultClient(RegistryKey root)
        {
            using var key = root.OpenSubKey(@"Software\Clients\Mail");
            return key?.GetValue(null) as string;
        }
        var client = DefaultClient(Registry.CurrentUser) ?? DefaultClient(Registry.LocalMachine);
        if (string.IsNullOrWhiteSpace(client)) return false;
        using var messaging = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Messaging Subsystem");
        return messaging?.GetValue("MAPI") is not string mapi || mapi == "1";
    }

    public static Task<MailOutcome> ComposeAsync(IReadOnlyList<string> files, string? recipient, nint parent)
    {
        if (!IsAvailable()) return Task.FromResult(MailOutcome.Unavailable);
        var completion = new TaskCompletionSource<MailOutcome>();
        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(Compose(files, recipient, parent));
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or SEHException)
            {
                completion.SetResult(MailOutcome.Failed);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return completion.Task;
    }

    static MailOutcome Compose(IReadOnlyList<string> files, string? recipient, nint parent)
    {
        var handles = new List<GCHandle>();
        char* Pin(string text)
        {
            var handle = GCHandle.Alloc((text + "\0").ToCharArray(), GCHandleType.Pinned);
            handles.Add(handle);
            return (char*)handle.AddrOfPinnedObject();
        }
        try
        {
            var descriptions = new FileDescription[files.Count];
            for (var i = 0; i < files.Count; i++)
            {
                descriptions[i] = new FileDescription { Position = uint.MaxValue, PathName = Pin(files[i]), FileName = Pin(Path.GetFileName(files[i])) };
            }
            var recipients = new Recipient[string.IsNullOrWhiteSpace(recipient) ? 0 : 1];
            if (recipients.Length == 1)
            {
                var address = recipient!.Trim();
                recipients[0] = new Recipient { RecipientClass = RecipientTo, Name = Pin(address), Address = Pin("SMTP:" + address) };
            }
            fixed (FileDescription* filePointer = descriptions)
            fixed (Recipient* recipientPointer = recipients)
            {
                var message = new Message
                {
                    FileCount = (uint)descriptions.Length,
                    Files = filePointer,
                    RecipientCount = (uint)recipients.Length,
                    Recipients = recipients.Length == 0 ? null : recipientPointer,
                };
                var result = SendMail(0, parent, &message, LogonUi | Dialog, 0);
                return result switch
                {
                    0 => MailOutcome.Composed,
                    UserAbort => MailOutcome.Cancelled,
                    _ => MailOutcome.Failed,
                };
            }
        }
        finally
        {
            foreach (var handle in handles) handle.Free();
        }
    }
}
