using System.Reflection;
using System.Text.Json;
using appointza.Controllers;
using appointza.Models;
using appointza.Models.Hospitality;
using appointza.Services;
using appointza.Utils;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

namespace appointza.Tests;

public class RoomPhotoTests
{
    static string Render(string template, OrganisationRoom room)
    {
        var site = new Sitedetails
        {
            organisationdetail = new Organisation { id = 35, name = "Napz" },
            locationdetail = new OrganisationLocation { id = 37, city = "Panruti", email = "", whatsapp_mobile = "" },
            hospitality_rooms = [room],
        };
        var org = new OrganisationDetail { organisationid = 35, organisationlocationid = 37, organisationname = "Napz" };
        return OrganisationSiteController.BindTemplate(template, site, org, "https://appointza.com", "https://appointza.com", [], []);
    }

    [Fact]
    public void Template_renders_resized_lazy_room_photo()
    {
        var room = new OrganisationRoom { id = 1, room_number = "103", room_name = "Deluxe Double Room", main_photo = "108", gallery_photos = ["108"] };
        var html = Render("<section>{{#rooms}}<article><img src=\"{{room.main_photo}}\" alt=\"{{room.name}}\"><h3>{{room.name}}</h3></article>{{/rooms}}</section>", room);

        Assert.Contains("https://appointza.com/api/Files/Get?id=108&amp;w=400", html);
        Assert.Contains("alt=\"Deluxe Double Room\"", html);
        Assert.Contains("loading=\"lazy\"", html);
        Assert.Contains("aspect-ratio:4/3", html);
        Assert.Contains("object-fit:cover", html);
        Assert.DoesNotContain("{{", html);
    }

    [Fact]
    public void Template_adds_photo_when_room_card_has_none_and_supports_aliases()
    {
        var room = new OrganisationRoom { id = 1, room_number = "104", main_photo = "", gallery_photos = ["109", "110"] };
        var added = Render("<section>{{#rooms}}<article><h3>{{room.name}}</h3></article>{{/rooms}}</section>", room);
        Assert.Contains("id=109&amp;w=400", added);
        Assert.Contains("id=110&amp;w=400", added);
        Assert.Contains("alt=\"Room 104\"", added);

        var aliases = Render("<section>{{#rooms}}<a data-a=\"{{image_url}}\" data-b=\"{{room.image_url}}\"></a>{{/rooms}}</section>", room);
        Assert.DoesNotContain("{{", aliases);
        Assert.Contains("data-a=\"https://appointza.com/api/Files/Get?id=109&amp;w=400\"", aliases);
    }

    [Fact]
    public void Template_uses_placeholder_when_room_has_no_photo()
    {
        var room = new OrganisationRoom { id = 1, room_number = "101" };
        var html = Render("<section>{{#rooms}}<article><img src=\"{{room.main_photo}}\" alt=\"x\"></article>{{/rooms}}</section>", room);
        Assert.Contains("No photo", html);
        Assert.Contains("aria-label=\"Room 101\"", html);
        Assert.DoesNotContain("<img", html);
    }

    [Fact]
    public void Public_room_dto_contains_photos_but_no_private_fields()
    {
        var room = new OrganisationRoom { id = 1, organisation_id = 35, room_number = "103", room_name = "Deluxe", main_photo = "108", gallery_photos = ["108", "109"] };
        room.guest = new RoomGuestData();
        var method = typeof(GuestHospitalityBookingService).GetMethod("ToPublicRoom", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        var dto = Assert.IsType<PublicBookableRoom>(method!.Invoke(null, [room]));

        Assert.Equal("108", dto.main_photo);
        Assert.Equal(new[] { "108", "109" }, dto.gallery_photos);
        Assert.Equal("/api/Files/Get?id=108&w=400", dto.image_url);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(dto));
        foreach (var name in new[] { "guest", "booking", "payment", "cleaning_assignment", "can_manage" })
            Assert.False(json.RootElement.TryGetProperty(name, out _));
    }

    [Fact]
    public void Thumbnail_reduces_large_images_and_ignores_non_images()
    {
        using var image = new Image<Rgba32>(1600, 1200);
        var random = new Random(1);
        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
                image[x, y] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
        using var stream = new MemoryStream();
        image.Save(stream, new PngEncoder());

        var thumb = FileThumbnail.Create(stream.ToArray(), FileThumbnail.ListWidth);
        Assert.NotNull(thumb);
        var info = Image.Identify(thumb!);
        Assert.Equal(400, info.Width);
        Assert.Equal(300, info.Height);
        Assert.Null(FileThumbnail.Create([1, 2, 3], 400));
        Assert.False(FileThumbnail.IsResizable("pdf"));
        Assert.Equal(960, FileThumbnail.NormalizeWidth(5000));
    }

    [Fact]
    public void Rejects_unsafe_room_photo_values()
    {
        Assert.Equal("", RoomPhotoTemplate.Url("javascript:alert(1)", "https://appointza.com"));
    }
}
