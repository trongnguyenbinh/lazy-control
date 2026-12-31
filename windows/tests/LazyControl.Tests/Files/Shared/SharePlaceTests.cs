using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class SharePlaceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("lazycontrol-place-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void The_shared_folder_is_a_new_one_in_the_chosen_place()
    {
        var place = new SharePlace([]).Find(_root);

        Assert.Null(place.Problem);
        Assert.Equal("Lazy Control Shared", Path.GetFileName(place.Folder));
        Assert.False(Directory.Exists(place.Folder));
    }

    [Fact]
    public void A_refused_folder_everything_in_it_and_the_folder_itself_are_refused()
    {
        var inside = Directory.CreateDirectory(Path.Combine(_root, "App", "deep")).FullName;
        var beside = Directory.CreateDirectory(Path.Combine(_root, "Apples")).FullName;
        var places = new SharePlace([Path.Combine(_root, "APP")]);

        Assert.Equal(PlaceProblem.Refused, places.Find(inside).Problem);
        Assert.Equal(PlaceProblem.Refused, places.Find(Path.Combine(_root, "App")).Problem);
        Assert.Null(places.Find(beside).Problem);
        Assert.Null(places.Find(_root).Problem);
    }

    [Fact]
    public void A_folder_of_another_origin_with_the_same_name_is_refused_and_our_own_is_taken_again()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "Lazy Control Shared")).FullName;
        Assert.Equal(PlaceProblem.Taken, new SharePlace([]).Find(_root).Problem);

        Directory.Delete(folder);
        FolderAccess.Create(folder);
        Assert.Null(new SharePlace([]).Find(_root).Problem);
        Assert.Equal(PlaceProblem.Refused, new SharePlace([]).Find(folder).Problem);
    }

    [Theory]
    [InlineData(@"\\localhost\share")]
    [InlineData(@"relative")]
    [InlineData("")]
    [InlineData(@"D:\this folder does not exist 7f3a")]
    public void A_place_that_is_no_local_folder_is_refused(string place) =>
        Assert.Equal(PlaceProblem.NotLocal, new SharePlace([]).Find(place).Problem);

    [Fact]
    public void Folders_of_windows_and_programs_are_refused_by_default()
    {
        var places = SharePlace.ForThisPc();

        Assert.Equal(PlaceProblem.Refused, places.Find(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).Problem);
        Assert.Equal(PlaceProblem.Refused, places.Find(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)).Problem);
        Assert.Equal(PlaceProblem.Refused, places.Find(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)).Problem);
    }
}
