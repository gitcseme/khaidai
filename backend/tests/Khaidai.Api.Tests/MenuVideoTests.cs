using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Manager films one short video of a dish; the worker makes small H.264 sizes of it and a poster, and Guests on
/// mobile data play it only when they choose. Khaidai Admin decides whether a Restaurant may have videos at all.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class MenuVideoTests(KhaidaiApp app)
{
    [Fact]
    public async Task Video_is_off_until_Khaidai_Admin_allows_it_and_turning_it_off_keeps_the_video()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kacchi = star.Items["Kacchi Biryani"];
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var admin = await app.SignedInAdmin();
        var clip = await Videos.Clip();

        Assert.Equal(new MediaLimitsDto(3, VideoAllowed: false), await admin.MediaLimits(star.Slug));
        Assert.False((await editor.Menu()).VideoAllowed);
        var refused = await editor.AddVideo(kacchi, clip);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("This Restaurant can't add videos to its Menu Items. Khaidai can change that.", await refused.ProblemDetail());

        await admin.AllowVideo(star.Slug);
        Assert.True((await editor.Menu()).VideoAllowed);
        await editor.AddedVideo(kacchi, clip);

        await admin.AllowVideo(star.Slug, allowed: false);
        await app.RunDueJobs();

        Assert.NotNull((await app.NewGuestPhone().Menu(star.TableKey)).Items.Single().Video);
        Assert.Equal(new MediaLimitsDto(3, VideoAllowed: false), await admin.MediaLimits(star.Slug));
    }

    [Fact]
    public async Task A_Managers_video_reaches_Guests_as_360p_and_480p_H264_with_a_poster_once_the_worker_has_made_them()
    {
        var (star, kacchi, editor) = await RestaurantWithVideoAllowed();
        var guest = app.NewGuestPhone();

        var added = await editor.AddedVideo(kacchi, await Videos.Clip(seconds: 4, width: 1280, height: 720));

        Assert.Equal(
            (4.0, 1.0, null, true, null),
            (Math.Round(added.Seconds), added.PosterAtSeconds, added.PosterUrl, added.PosterPending, added.PlayUrl));
        Assert.Null((await guest.Menu(star.TableKey)).Items.Single().Video);

        await app.RunDueJobs();

        var video = (await guest.Menu(star.TableKey)).Items.Single().Video!;
        Assert.Equal(4, Math.Round(video.Seconds));
        var small = await guest.Http.DownloadVideo(video.Small.Url);
        var large = await guest.Http.DownloadVideo(video.Large.Url);
        Assert.Equal(("video/mp4", new VideoProbe("h264", 640, 360, 4, HasAudio: true)), await Described(small));
        Assert.Equal(("video/mp4", new VideoProbe("h264", 854, 480, 4, HasAudio: true)), await Described(large));
        Assert.Equal(
            (small.Bytes.Length, 640, 360, large.Bytes.Length, 854, 480),
            ((int)video.Small.Bytes, video.Small.Width, video.Small.Height, (int)video.Large.Bytes, video.Large.Width, video.Large.Height));
        Assert.Equal("image/webp", (await guest.Http.Download(video.PosterUrl)).ContentType);
        Assert.Equal((video.PosterUrl, video.Large.Url), ((await editor.Item(kacchi)).Video!.PosterUrl, (await editor.Item(kacchi)).Video!.PlayUrl));
    }

    [Fact]
    public async Task The_original_is_deleted_once_the_videos_sizes_and_poster_are_made_and_never_before()
    {
        var (star, kacchi, editor) = await RestaurantWithVideoAllowed();
        var guest = app.NewGuestPhone();
        await editor.AddedVideo(kacchi, await Videos.Clip());

        // Until the sizes are made, the original is the only copy: it must still be there to make them from.
        await app.RunJob(DeleteOriginals);
        await app.RunDueJobs();

        var video = (await guest.Menu(star.TableKey)).Items.Single().Video!;
        Assert.Equal(HttpStatusCode.OK, (await guest.Http.GetAsync(video.Large.Url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.Http.GetAsync(OriginalUrl(video))).StatusCode);
    }

    [Fact]
    public async Task An_original_that_couldnt_be_deleted_is_logged_and_goes_at_the_next_run_while_Guests_see_the_video()
    {
        var (star, kacchi, editor) = await RestaurantWithVideoAllowed();
        var guest = app.NewGuestPhone();

        var video = await VideoWithItsOriginalStillKept(star, kacchi, editor, guest);

        var original = OriginalUrl(video);
        Assert.Equal(HttpStatusCode.OK, (await guest.Http.GetAsync(video.Small.Url)).StatusCode);
        var logged = Assert.Single(
            app.WarningLog.Warnings,
            p => p.Exception is not null && p.Exception.Message.Contains(original["/media/".Length..]));
        Assert.StartsWith("Couldn't delete the original of Menu video", logged.Message);

        await app.RunDueJobs();

        Assert.Equal(HttpStatusCode.NotFound, (await guest.Http.GetAsync(original)).StatusCode);
        Assert.Equal(video, (await guest.Menu(star.TableKey)).Items.Single().Video);
    }

    [Fact]
    public async Task Removing_a_video_whose_original_is_still_kept_deletes_the_original_too()
    {
        var (star, kacchi, editor) = await RestaurantWithVideoAllowed();
        var guest = app.NewGuestPhone();
        var video = await VideoWithItsOriginalStillKept(star, kacchi, editor, guest);

        (await editor.RemoveVideo(kacchi)).EnsureSuccessStatusCode();

        foreach (var url in (string[])[OriginalUrl(video), video.PosterUrl, video.Small.Url, video.Large.Url])
        {
            Assert.Equal(HttpStatusCode.NotFound, (await guest.Http.GetAsync(url)).StatusCode);
        }
    }

    [Fact]
    public async Task A_phone_downloads_a_video_a_range_at_a_time()
    {
        var (star, kacchi, editor) = await RestaurantWithVideoAllowed();
        await editor.AddedVideo(kacchi, await Videos.Clip());
        await app.RunDueJobs();
        var guest = app.NewGuestPhone();
        var url = (await guest.Menu(star.TableKey)).Items.Single().Video!.Small.Url;

        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 99);
        var response = await guest.Http.SendAsync(request);

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal(100, (await response.Content.ReadAsByteArrayAsync()).Length);
    }

    [Fact]
    public async Task A_portrait_video_keeps_its_shape_and_is_never_made_larger()
    {
        var (star, kacchi, editor) = await RestaurantWithVideoAllowed();

        await editor.AddedVideo(kacchi, await Videos.Clip(seconds: 2, width: 400, height: 720));
        await app.RunDueJobs();

        var video = (await app.NewGuestPhone().Menu(star.TableKey)).Items.Single().Video!;
        Assert.Equal((360, 648), (video.Small.Width, video.Small.Height));
        Assert.Equal((400, 720), (video.Large.Width, video.Large.Height));
    }

    [Fact]
    public async Task A_Manager_changes_the_poster_to_another_moment_and_the_old_poster_goes()
    {
        var (star, kacchi, editor) = await RestaurantWithVideoAllowed();
        var guest = app.NewGuestPhone();
        await editor.AddedVideo(kacchi, await Videos.Clip());
        await app.RunDueJobs();
        var made = (await guest.Menu(star.TableKey)).Items.Single().Video!;
        var first = made.PosterUrl;
        Assert.Equal(HttpStatusCode.NotFound, (await guest.Http.GetAsync(OriginalUrl(made))).StatusCode);

        (await editor.ChangePoster(kacchi, 2.5)).EnsureSuccessStatusCode();

        var changing = (await editor.Item(kacchi)).Video!;
        Assert.Equal((2.5, first, true), (changing.PosterAtSeconds, changing.PosterUrl, changing.PosterPending));
        Assert.Equal(first, (await guest.Menu(star.TableKey)).Items.Single().Video!.PosterUrl);

        await app.RunDueJobs();

        var second = (await guest.Menu(star.TableKey)).Items.Single().Video!.PosterUrl;
        Assert.Equal((second, false), ((await editor.Item(kacchi)).Video!.PosterUrl, (await editor.Item(kacchi)).Video!.PosterPending));
        Assert.NotEqual(first, second);
        Assert.Equal("image/webp", (await guest.Http.Download(second)).ContentType);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.Http.GetAsync(first)).StatusCode);
        Assert.Equal("Changed the video poster of Kacchi Biryani", (await editor.Edits())[0].What);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public async Task A_poster_moment_outside_the_video_is_refused(double atSeconds)
    {
        var (_, kacchi, editor) = await RestaurantWithVideoAllowed();
        await editor.AddedVideo(kacchi, await Videos.Clip(seconds: 4));

        var response = await editor.ChangePoster(kacchi, atSeconds);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("Pick a moment from 0 to 4 seconds into the video.", await response.ProblemDetail());
    }

    [Fact]
    public async Task A_Menu_Item_has_one_video_and_a_removed_video_is_gone_for_good()
    {
        var (star, kacchi, editor) = await RestaurantWithVideoAllowed();
        var guest = app.NewGuestPhone();
        await editor.AddedVideo(kacchi, await Videos.Clip());
        await app.RunDueJobs();
        var shown = (await guest.Menu(star.TableKey)).Items.Single().Video!;

        var second = await editor.AddVideo(kacchi, await Videos.Clip());
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("A Menu Item has one video. Remove it first.", await second.ProblemDetail());

        (await editor.RemoveVideo(kacchi)).EnsureSuccessStatusCode();

        Assert.Null((await guest.Menu(star.TableKey)).Items.Single().Video);
        Assert.Null((await editor.Item(kacchi)).Video);
        foreach (var url in (string[])[OriginalUrl(shown), shown.PosterUrl, shown.Small.Url, shown.Large.Url])
        {
            Assert.Equal(HttpStatusCode.NotFound, (await guest.Http.GetAsync(url)).StatusCode);
        }

        Assert.Equal(
            ["Removed the video from Kacchi Biryani", "Added a video to Kacchi Biryani"],
            (await editor.Edits()).Take(2).Select(e => e.What));
        await editor.AddedVideo(kacchi, await Videos.Clip());
    }

    public static TheoryData<string, Func<Task<VideoFile>>, string> NotVideos => new()
    {
        { "a video over 15 seconds", () => Videos.Clip(seconds: 17, width: 320, height: 240), "A video is at most 15 seconds. Trim it first." },
        { "text that says it is an MP4", () => Task.FromResult(Videos.NotAVideo), "That file isn't a video Khaidai can read. Use an MP4, MOV or WebM video." },
        { "a photo", async () => new VideoFile(Photos.Dish().Bytes, "image/jpeg"), "A video is an MP4, MOV or WebM file." },
        { "a video over 60 MB", () => Task.FromResult(new VideoFile(new byte[60 * 1024 * 1024 + 1], "video/mp4")), "A video is at most 60 MB." },
    };

    [Theory]
    [MemberData(nameof(NotVideos))]
    public async Task What_isnt_a_usable_video_is_refused(string _, Func<Task<VideoFile>> file, string why)
    {
        var (_, kacchi, editor) = await RestaurantWithVideoAllowed();

        var response = await editor.AddVideo(kacchi, await file());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(why, await response.ProblemDetail());
        Assert.Null((await editor.Item(kacchi)).Video);
    }

    [Fact]
    public async Task A_Manager_cant_add_a_video_to_another_Restaurants_Menu_Item()
    {
        var (_, kacchi, _) = await RestaurantWithVideoAllowed();
        var (_, _, otherEditor) = await RestaurantWithVideoAllowed();

        var response = await otherEditor.AddVideo(kacchi, await Videos.Clip());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Kitchen_Staff_cant_add_a_video()
    {
        var (star, kacchi, _) = await RestaurantWithVideoAllowed();
        var editor = (await app.SignedInStaff(star, StaffRole.Kitchen)).MenuEditor();

        var response = await editor.AddVideo(kacchi, await Videos.Clip());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Khaidai_Admin_adds_a_video_on_the_Restaurants_behalf()
    {
        var (star, kacchi, _) = await RestaurantWithVideoAllowed();
        var editor = (await app.SignedInAdmin()).MenuEditor(star.Slug);

        await editor.AddedVideo(kacchi, await Videos.Clip());
        await app.RunDueJobs();

        Assert.NotNull((await app.NewGuestPhone().Menu(star.TableKey)).Items.Single().Video);
        var edit = (await editor.Edits())[0];
        Assert.Equal(("KhaidaiAdmin", "Added a video to Kacchi Biryani"), (edit.Editor, edit.What));
    }

    /// <summary>The scheduled job that deletes the originals of videos already made.</summary>
    private const string DeleteOriginals = "delete-menu-video-originals";

    /// <summary>Where a video's original is served from while it is kept: next to its sizes.</summary>
    private static string OriginalUrl(MenuVideoDto video) => video.Large.Url.Replace("/480p.mp4", "/original.mp4");

    /// <summary>A Restaurant with one Menu Item, whose Manager Khaidai Admin lets add a video.</summary>
    private async Task<(SeededRestaurant Star, Guid Kacchi, MenuEditor Editor)> RestaurantWithVideoAllowed()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        await (await app.SignedInAdmin()).AllowVideo(star.Slug);

        return (star, star.Items["Kacchi Biryani"], (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor());
    }

    /// <summary>
    /// A video Guests see whose original couldn't be deleted yet: just like one made before originals were deleted at
    /// all.
    /// </summary>
    private async Task<MenuVideoDto> VideoWithItsOriginalStillKept(
        SeededRestaurant star,
        Guid kacchi,
        MenuEditor editor,
        GuestPhone guest)
    {
        await editor.AddedVideo(kacchi, await Videos.Clip());
        using (app.MediaStore.RefuseDeletes())
        {
            await app.RunDueJobs();
        }

        var video = (await guest.Menu(star.TableKey)).Items.Single().Video!;
        Assert.Equal(HttpStatusCode.OK, (await guest.Http.GetAsync(OriginalUrl(video))).StatusCode);

        return video;
    }

    /// <summary>A video's type, codec, size and whole seconds, as a phone would play it.</summary>
    private static async Task<(string, VideoProbe)> Described(VideoFile file)
    {
        var probe = await file.Probe();

        return (file.ContentType, probe with { Seconds = Math.Round(probe.Seconds) });
    }
}
