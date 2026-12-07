using Smallarizo.Core;

namespace Smallarizo.Sessions;

public interface IMailComposer
{
    Task<MailOutcome> Compose(IReadOnlyList<string> files, string? recipient);
}
