using Smallarizo.Core;
using Smallarizo.Shell;

namespace Smallarizo.App;

sealed class MapiMailComposer(Func<nint> owner) : IMailComposer
{
    public Task<MailOutcome> Compose(IReadOnlyList<string> files, string? recipient) => MapiMail.ComposeAsync(files, recipient, owner());
}
