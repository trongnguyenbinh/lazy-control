using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Content;

public sealed class ContentRequestTests
{
    private readonly ContentRequests _requests = new();
    private readonly Dictionary<int, PcMessage> _answers = [];

    public static TheoryData<string> Limits => ContentSamples.Names("contentLimits");

    [Theory]
    [MemberData(nameof(Limits))]
    public void WhatThePhoneWouldCloseForIsNotSent(string name)
    {
        foreach (var step in ContentSamples.Find("contentLimits", name).GetProperty("steps").EnumerateArray())
        {
            if (step.TryGetProperty("closes", out _)) Assert.Throws<InvalidOperationException>(() => Do(step));
            else Do(step);
        }
    }

    [Fact]
    public void AnAnswerWithoutAQuestionIsRefused()
    {
        foreach (var answer in new[] { Failed(1), Page(1), Done(1), Picture(1) }) Assert.Throws<InvalidDataException>(() => _requests.Answer(answer));
        _requests.Add(new(PcMessageType.ContentAsk, new ContentAsk(1, ContentArea.Photos, 10).ToBytes()));
        _requests.Answer(Page(1));
        Assert.Throws<InvalidDataException>(() => _requests.Answer(Page(1)));
    }

    [Fact]
    public void AnAnswerOfTheWrongTypeIsRefused()
    {
        _requests.Add(new(PcMessageType.ContentAsk, new ContentAsk(1, ContentArea.Photos, 10).ToBytes()));
        _requests.Add(new(PcMessageType.PictureAsk, new PictureAsk(2, 21, PictureSize.Small).ToBytes()));
        _requests.Add(new(PcMessageType.ContentAct, new ContentAct(3, ContentAction.Get, [21]).ToBytes()));
        foreach (var answer in new[] { Done(1), Picture(1), Page(2), Done(2), Page(3), Picture(3), Failed(3) })
            Assert.Throws<InvalidDataException>(() => _requests.Answer(answer));
        _requests.Answer(Page(1));
        _requests.Answer(Picture(2));
        _requests.Answer(Done(3));
    }

    [Fact]
    public void APictureAgainstTheRulesIsRefused()
    {
        _requests.Add(new(PcMessageType.PictureAsk, new PictureAsk(1, 21, PictureSize.Small).ToBytes()));
        Assert.Throws<InvalidDataException>(() => _requests.Answer(new(PcMessageType.PictureGiven, [1, 0, 0, 0, 0x89, 0x50])));
    }

    [Theory]
    [InlineData(PcMessageType.ContentAsk, """{"request":1,"area":"photos","count":1}""")]
    [InlineData(PcMessageType.ContentState, "{}")]
    [InlineData(PcMessageType.Alive, "")]
    [InlineData(PcMessageType.Notice, "{}")]
    public void AMessageThatDoesNotBelongThereIsRefused(PcMessageType type, string content) =>
        Assert.Throws<InvalidDataException>(() => _requests.Answer(new(type, System.Text.Encoding.UTF8.GetBytes(content))));

    [Fact]
    public void AChangeNeedsNoQuestion() => _requests.Answer(new(PcMessageType.ContentChanged, [2]));

    private void Do(JsonElement step)
    {
        var (name, number) = step.EnumerateObject().Where(field => field.Name != "closes").Select(field => (field.Name, field.Value.GetInt32())).Single();
        switch (name)
        {
            case "list":
                Ask(number, new(PcMessageType.ContentAsk, new ContentAsk(number, ContentArea.Photos, 10).ToBytes()), Page(number));
                break;
            case "small":
                Ask(number, new(PcMessageType.PictureAsk, new PictureAsk(number, 21, PictureSize.Small).ToBytes()), Failed(number));
                break;
            case "large":
                Ask(number, new(PcMessageType.PictureAsk, new PictureAsk(number, 21, PictureSize.Large).ToBytes()), Failed(number));
                break;
            case "act":
                Ask(number, new(PcMessageType.ContentAct, new ContentAct(number, ContentAction.Get, [21]).ToBytes()), Done(number));
                break;
            case "cancel":
                _requests.Add(new(PcMessageType.ContentCancel, PcMessage.Number(number)));
                break;
            case "answer":
                _requests.Answer(_answers[number]);
                break;
            default:
                throw new InvalidOperationException($"The step {name} is not known.");
        }
    }

    private void Ask(int number, PcMessage question, PcMessage answer)
    {
        _requests.Add(question);
        _answers[number] = answer;
    }

    private static PcMessage Page(int number) => new(PcMessageType.ContentPage, PcJson.Write(new { request = number, items = Array.Empty<int>() }));

    private static PcMessage Failed(int number) => new(PcMessageType.ContentFailed, [.. PcMessage.Number(number), 2]);

    private static PcMessage Done(int number) => new(PcMessageType.ContentDone, PcJson.Write(new { request = number, result = "refused" }));

    private static PcMessage Picture(int number) => new(PcMessageType.PictureGiven, [.. PcMessage.Number(number), .. ContentSamples.Content("pictureGiven")[4..]]);
}
