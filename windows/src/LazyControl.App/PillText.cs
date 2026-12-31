namespace LazyControl;

public enum PillAction { Control, Reason, Back, Hide }

public sealed record PillChange(PillAction Action, string Text = "");

public sealed class PillText
{
    private string? _control;
    private string? _shown;
    private object? _press;
    private bool _isCovered;

    public PillChange? Next(string? control, string? reason, object? press = null)
    {
        var wanted = control ?? reason;
        var wasControlled = _control is not null;
        var wasCovered = _isCovered;
        var isSamePress = ReferenceEquals(press, _press);
        _isCovered = wasCovered && control is null && reason is not null && isSamePress;
        var isSame = _isCovered || (wasCovered ? wanted is null : wanted == _shown);
        (_control, _shown, _press) = (control, wanted, press);
        return isSame ? null
            : wanted is not null ? new(control is null ? PillAction.Reason : PillAction.Control, wanted)
            : new(wasControlled ? PillAction.Back : PillAction.Hide);
    }

    public void Cover() => _isCovered = _shown is not null;
}
