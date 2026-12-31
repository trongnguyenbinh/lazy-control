using LazyControl.Core;

namespace LazyControl;

public interface ISystemClipboard : IDisposable
{
    void Share(bool shares);
    void Keep(bool keeps);
    void Copy(ClipboardEntry entry, Action copied);
}
