using System.Net;
using Khaidai.Api.Tests.Harness;
using SkiaSharp;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// Managers photograph dishes with their phone; the worker makes small, sharp sizes of each photo, and Guests see
/// them on the Menu and in the detail page's gallery. Khaidai Admin decides how many photos a Menu Item may have.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class MenuPhotoTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Managers_photo_reaches_Guests_in_small_modern_sizes_once_the_worker_has_made_them()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kacchi = star.Items["Kacchi Biryani"];
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var guest = app.NewGuestPhone();

        var added = await editor.AddedPhoto(kacchi);

        Assert.Null(added.ThumbnailUrl);
        Assert.Empty((await guest.Menu(star.TableKey)).Items.Single().Photos);

        await app.RunDueJobs();

        var photo = Assert.Single((await guest.Menu(star.TableKey)).Items.Single().Photos);
        var thumbnail = await guest.Http.Download(photo.ThumbnailUrl);
        var large = await guest.Http.Download(photo.LargeUrl);

        Assert.Equal(("image/webp", 320, 240, SKEncodedImageFormat.Webp), Described(thumbnail));
        Assert.InRange(thumbnail.Bytes.Length, 1, 30 * 1024);
        Assert.Equal(("image/webp", 960, 720, SKEncodedImageFormat.Webp), Described(large));
        Assert.Equal(photo.ThumbnailUrl, Assert.Single((await editor.Item(kacchi)).Photos).ThumbnailUrl);
    }

    [Fact]
    public async Task The_first_photo_is_the_thumbnail_and_a_removed_photo_is_gone_for_good()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kacchi = star.Items["Kacchi Biryani"];
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var guest = app.NewGuestPhone();

        var plate = await editor.AddedPhoto(kacchi, Photos.Dish(1440, 1080));
        var closeUp = await editor.AddedPhoto(kacchi, Photos.Dish(1200, 900));
        await app.RunDueJobs();
        var shown = (await guest.Menu(star.TableKey)).Items.Single().Photos;

        (await editor.OrderPhotos(kacchi, closeUp.Id, plate.Id)).EnsureSuccessStatusCode();

        Assert.Equal(
            [shown[1].ThumbnailUrl, shown[0].ThumbnailUrl],
            (await guest.Menu(star.TableKey)).Items.Single().Photos.Select(p => p.ThumbnailUrl));

        (await editor.RemovePhoto(kacchi, closeUp.Id)).EnsureSuccessStatusCode();

        Assert.Equal([shown[0]], (await guest.Menu(star.TableKey)).Items.Single().Photos);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.Http.GetAsync(shown[1].LargeUrl)).StatusCode);
        Assert.Equal(
            ["Removed a photo from Kacchi Biryani", "Reordered the photos of Kacchi Biryani", "Added a photo to Kacchi Biryani"],
            (await editor.Edits()).Take(3).Select(e => e.What));
    }

    [Fact]
    public async Task A_new_order_that_leaves_out_a_photo_is_refused()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kacchi = star.Items["Kacchi Biryani"];
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var first = await editor.AddedPhoto(kacchi);
        await editor.AddedPhoto(kacchi);

        var response = await editor.OrderPhotos(kacchi, first.Id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task A_Menu_Item_has_at_most_3_photos_until_Khaidai_Admin_changes_it_and_lowering_it_keeps_them()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kacchi = star.Items["Kacchi Biryani"];
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var admin = await app.SignedInAdmin();

        Assert.Equal(new MediaLimitsDto(3), await admin.MediaLimits(star.Slug));
        for (var i = 0; i < 3; i++)
        {
            await editor.AddedPhoto(kacchi);
        }

        var fourth = await editor.AddPhoto(kacchi, Photos.Dish());
        Assert.Equal(HttpStatusCode.Conflict, fourth.StatusCode);
        Assert.Equal("A Menu Item has at most 3 photos at this Restaurant. Remove one first.", await fourth.ProblemDetail());

        (await admin.SetMediaLimits(star.Slug, 4)).EnsureSuccessStatusCode();
        await editor.AddedPhoto(kacchi);

        (await admin.SetMediaLimits(star.Slug, 2)).EnsureSuccessStatusCode();
        await app.RunDueJobs();

        Assert.Equal(4, (await app.NewGuestPhone().Menu(star.TableKey)).Items.Single().Photos.Count);
        Assert.Equal(2, (await editor.Menu()).MaxPhotosPerMenuItem);
        Assert.Equal(HttpStatusCode.Conflict, (await editor.AddPhoto(kacchi, Photos.Dish())).StatusCode);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    public async Task Khaidai_Admin_sets_from_0_to_10_photos_per_Menu_Item(int nonsense)
    {
        var star = await app.Arrange.Restaurant();
        var admin = await app.SignedInAdmin();

        var response = await admin.SetMediaLimits(star.Slug, nonsense);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("A Menu Item may have from 0 to 10 photos.", await response.ProblemDetail());
        Assert.Equal(new MediaLimitsDto(3), await admin.MediaLimits(star.Slug));
    }

    [Fact]
    public async Task Only_Khaidai_Admin_sets_the_media_limits()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var response = await owner.Http.PutMediaLimits(star.Slug, 10);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    public static TheoryData<string, PhotoFile, string> NotPhotos => new()
    {
        { "text that says it is a JPEG", Photos.NotAPhoto, "That file isn't a photo Khaidai can read. Use a JPEG, PNG or WebP image." },
        { "a photo too small to stay sharp", Photos.Dish(640, 480), "A photo is at least 960 × 720 pixels, so it stays sharp." },
        { "a file of another type", Photos.Dish() with { ContentType = "image/gif" }, "A photo is a JPEG, PNG or WebP image." },
        { "a photo over 5 MB", new PhotoFile(new byte[5 * 1024 * 1024 + 1], "image/jpeg"), "A photo is at most 5 MB." },
        { "a small file claiming a huge image", Photos.ClaimingHugeSize(), "A photo is at most 50 megapixels." },
    };

    [Theory]
    [MemberData(nameof(NotPhotos))]
    public async Task What_isnt_a_usable_photo_is_refused(string _, PhotoFile file, string why)
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var kacchi = star.Items["Kacchi Biryani"];
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();

        var response = await editor.AddPhoto(kacchi, file);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(why, await response.ProblemDetail());
        Assert.Empty((await editor.Item(kacchi)).Photos);
    }

    [Fact]
    public async Task A_Manager_cant_add_photos_to_another_Restaurants_Menu_Item()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var other = await app.Arrange.Restaurant(("Tehari", 22_000));
        var editor = (await app.SignedInStaff(other, StaffRole.Manager)).MenuEditor();

        var response = await editor.AddPhoto(star.Items["Kacchi Biryani"], Photos.Dish());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Kitchen_Staff_cant_add_photos()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var editor = (await app.SignedInStaff(star, StaffRole.Kitchen)).MenuEditor();

        var response = await editor.AddPhoto(star.Items["Kacchi Biryani"], Photos.Dish());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Khaidai_Admin_adds_photos_on_the_Restaurants_behalf()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var editor = (await app.SignedInAdmin()).MenuEditor(star.Slug);

        await editor.AddedPhoto(star.Items["Kacchi Biryani"]);
        await app.RunDueJobs();

        Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items.Single().Photos);
        var edit = (await editor.Edits())[0];
        Assert.Equal(("KhaidaiAdmin", "Added a photo to Kacchi Biryani"), (edit.Editor, edit.What));
    }

    [Fact]
    public async Task Each_Category_has_its_own_colour_for_Menu_Items_without_a_photo_which_a_Manager_can_change()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var kebabs = await editor.AddedCategory("Kebabs");
        var drinks = await editor.AddedCategory("Drinks");
        await editor.AddedItem(Item(kebabs.Id, "Seekh Kebab", 18_000));
        await editor.AddedItem(Item(drinks.Id, "Mango Lassi", 9_000));

        (await editor.OrderCategories(drinks.Id, kebabs.Id)).EnsureSuccessStatusCode();
        (await editor.RenameCategory(kebabs.Id, new Bilingual("Grill", null))).EnsureSuccessStatusCode();
        (await editor.UpdateCategory(drinks.Id, new CategoryRequest(new Bilingual("Drinks", null), Colour: "#1971c2")))
            .EnsureSuccessStatusCode();

        Assert.Equal(("#d9480f", "#2b8a3e"), (kebabs.Colour, drinks.Colour));
        Assert.Equal(
            [("Drinks", "#1971c2"), ("Grill", "#d9480f")],
            (await app.NewGuestPhone().Menu(star.TableKey)).Categories.Select(c => (c.Name.En!, c.Colour)));
    }

    [Fact]
    public async Task A_colour_off_the_fixed_palette_is_refused()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();

        var response = await editor.AddCategory(new CategoryRequest(new Bilingual("Kebabs", null), Colour: "#123456"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("Pick the Category's colour from Khaidai's colours.", await response.ProblemDetail());
    }

    private static (string, int, int, SKEncodedImageFormat) Described(PhotoFile file)
    {
        var (width, height, format) = file.Read();

        return (file.ContentType, width, height, format);
    }
}
