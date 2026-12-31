namespace LazyControl.Core;

public sealed class ContentRequests
{
    private const int MaxLists = 4;
    private const int MaxSmall = 8;
    private const int MaxLarge = 2;
    private const int MaxActs = 4;
    private readonly Dictionary<int, object> _open = [];
    private int _highest;

    public void Add(PcMessage message)
    {
        switch (message.Type)
        {
            case PcMessageType.ContentAsk:
                var ask = message.AsContentAsk;
                Open(ask.Request, ask, MaxLists, other => other is ContentAsk);
                break;
            case PcMessageType.PictureAsk:
                var picture = message.AsPictureAsk;
                var isLarge = picture.Size == PictureSize.Large;
                Open(picture.Request, picture, isLarge ? MaxLarge : MaxSmall, other => other is PictureAsk { Size: var size } && size == PictureSize.Large == isLarge);
                break;
            case PcMessageType.ContentAct:
                var act = message.AsContentAct;
                Open(act.Request, act, MaxActs, other => other is ContentAct);
                break;
            case PcMessageType.ContentCancel when message.AsContentCancel <= _highest:
                break;
            default:
                throw new InvalidOperationException($"{message.Type} cannot be sent now.");
        }
    }

    public void Answer(PcMessage message)
    {
        switch (message.Type)
        {
            case PcMessageType.ContentChanged:
                return;
            case PcMessageType.ContentPage when message.AsContentPage is var page && Find<ContentAsk>(page.Request) is { } ask:
                page.Check(ask);
                _open.Remove(page.Request);
                return;
            case PcMessageType.PictureGiven when message.AsPictureGiven is var given && Find<PictureAsk>(given.Request) is { } picture:
                JpegWalk.Passes(given.Jpeg, picture.Size);
                _open.Remove(given.Request);
                return;
            case PcMessageType.ContentFailed when message.AsContentFailed.Request is var request && _open.GetValueOrDefault(request) is ContentAsk or PictureAsk:
                _open.Remove(request);
                return;
            case PcMessageType.ContentDone when message.AsContentDone.Request is var request && Find<ContentAct>(request) is not null:
                _open.Remove(request);
                return;
            default:
                throw new InvalidDataException($"{message.Type} answers nothing that is open.");
        }
    }

    private T? Find<T>(int request) where T : class => _open.GetValueOrDefault(request) as T;

    private void Open(int request, object question, int limit, Func<object, bool> isSame)
    {
        if (request <= _highest) throw new InvalidOperationException("The number of the request does not rise.");
        if (_open.Values.Count(isSame) >= limit) throw new InvalidOperationException("Too many requests are open.");
        _highest = request;
        _open[request] = question;
    }
}
