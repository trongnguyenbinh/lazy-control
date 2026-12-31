using LazyControl.Core;

namespace LazyControl;

public sealed record NoticeCard(string Address, string Device, DeviceNotice Notice)
{
    public bool IsFor(string address, int id) => Address == address && Notice.Id == id;

    public override string ToString() => $"Card {Notice.Id}";
}

public sealed class NoticeCards(TimeProvider clock)
{
    private const int MaxCards = 3;
    private static readonly TimeSpan ShownFor = TimeSpan.FromSeconds(6);
    private readonly List<(NoticeCard Card, long Since)> _cards = [];
    private bool _isHeld;

    public IReadOnlyList<NoticeCard> Shown => [.. _cards.Select(shown => shown.Card)];

    public bool Add(NoticeCard card)
    {
        Remove(card.Address, card.Notice.Id);
        if (_cards.Count == MaxCards) return false;
        _cards.Add((card, clock.GetTimestamp()));
        return true;
    }

    public void Renew(Func<NoticeCard, DeviceNotice?> find)
    {
        for (var i = _cards.Count - 1; i >= 0; i--)
        {
            if (find(_cards[i].Card) is { } notice) _cards[i] = _cards[i] with { Card = _cards[i].Card with { Notice = notice } };
            else _cards.RemoveAt(i);
        }
    }

    public void Remove(string address, int id) => _cards.RemoveAll(shown => shown.Card.IsFor(address, id));

    public void Hold(bool isHeld)
    {
        if (_isHeld && !isHeld)
            for (var i = 0; i < _cards.Count; i++) _cards[i] = _cards[i] with { Since = clock.GetTimestamp() };
        _isHeld = isHeld;
    }

    public void RemoveOver()
    {
        if (!_isHeld) _cards.RemoveAll(shown => clock.GetElapsedTime(shown.Since) >= ShownFor);
    }

    public void Clear() => _cards.Clear();
}
