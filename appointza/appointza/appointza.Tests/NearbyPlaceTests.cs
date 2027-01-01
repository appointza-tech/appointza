using appointza.Models.Hospitality;
using appointza.Services;

namespace appointza.Tests;

public class NearbyPlaceTests
{
    [Fact]
    public void NormalizeSave_TrimsAndNormalisesFields()
    {
        var result = OrganisationNearbyPlaceService.NormalizeSave(new NearbyPlaceSaveReq
        {
            organisationlocationid = 37,
            name = "  Panruti Bus Stand ",
            category = "Bus Stand",
            distance_text = " 1 km ",
            travel_time_text = "  ",
            note = " Local buses ",
        });

        Assert.Equal("Panruti Bus Stand", result.name);
        Assert.Equal("bus_stand", result.category);
        Assert.Equal("1 km", result.distance_text);
        Assert.Null(result.travel_time_text);
        Assert.Equal("Local buses", result.note);
        Assert.True(result.is_visible);
    }

    [Fact]
    public void NormalizeSave_BlankCategoryBecomesOther()
    {
        var result = OrganisationNearbyPlaceService.NormalizeSave(new NearbyPlaceSaveReq
        {
            organisationlocationid = 37,
            name = "Somewhere",
            category = "",
        });
        Assert.Equal("other", result.category);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void NormalizeSave_RequiresName(string name)
    {
        var ex = Assert.Throws<ArgumentException>(() => OrganisationNearbyPlaceService.NormalizeSave(new NearbyPlaceSaveReq
        {
            organisationlocationid = 37,
            name = name,
        }));
        Assert.Contains("name", ex.Message);
    }

    [Fact]
    public void NormalizeSave_RequiresLocation()
    {
        Assert.Throws<ArgumentException>(() => OrganisationNearbyPlaceService.NormalizeSave(new NearbyPlaceSaveReq
        {
            organisationlocationid = 0,
            name = "Beach",
        }));
    }

    [Fact]
    public void NormalizeSave_RejectsUnknownCategory()
    {
        Assert.Throws<ArgumentException>(() => OrganisationNearbyPlaceService.NormalizeSave(new NearbyPlaceSaveReq
        {
            organisationlocationid = 37,
            name = "Beach",
            category = "casino",
        }));
    }

    [Fact]
    public void NormalizeSave_RejectsNegativeDistance()
    {
        Assert.Throws<ArgumentException>(() => OrganisationNearbyPlaceService.NormalizeSave(new NearbyPlaceSaveReq
        {
            organisationlocationid = 37,
            name = "Beach",
            distance_km = -1,
        }));
    }

    [Fact]
    public void NormalizeSave_TruncatesLongValues()
    {
        var result = OrganisationNearbyPlaceService.NormalizeSave(new NearbyPlaceSaveReq
        {
            organisationlocationid = 37,
            name = new string('a', 250),
            note = new string('b', 700),
            image_url = "  /api/Files/Get?id=108  ",
        });
        Assert.Equal(200, result.name.Length);
        Assert.Equal(500, result.note?.Length);
        Assert.Equal("/api/Files/Get?id=108", result.image_url);
    }

    [Fact]
    public void Categories_MatchTheAgreedList()
    {
        Assert.Equal(
            new[]
            {
                "attraction", "temple", "beach", "restaurant", "cafe", "shopping",
                "bus_stand", "railway_station", "airport", "hospital", "atm", "other",
            },
            OrganisationNearbyPlaceService.Categories);
    }

    [Theory]
    [InlineData("railway_station", "Railway station")]
    [InlineData("bus-stand", "Bus stand")]
    [InlineData("unknown", "Other")]
    [InlineData(null, "Other")]
    public void CategoryLabel_IsHumanReadable(string? category, string expected)
    {
        Assert.Equal(expected, OrganisationNearbyPlaceService.CategoryLabel(category));
    }

    [Fact]
    public void EveryCategory_HasAnIcon()
    {
        foreach (var category in OrganisationNearbyPlaceService.Categories)
            Assert.False(string.IsNullOrWhiteSpace(OrganisationNearbyPlaceService.CategoryIcon(category)));
    }

    [Fact]
    public void ToPublic_CopiesDisplayFieldsOnly()
    {
        var pub = OrganisationNearbyPlaceService.ToPublic(new OrganisationLocationNearbyPlace
        {
            id = 5,
            organisationid = 35,
            organisationlocationid = 37,
            name = "Silver Beach",
            category = "beach",
            distance_text = "25 km",
            distance_km = 25m,
            note = "Bay of Bengal",
            image_url = "/api/Files/Get?id=128",
            sort_order = 3,
            is_visible = true,
        });
        Assert.Equal(5, pub.id);
        Assert.Equal("Silver Beach", pub.name);
        Assert.Equal("beach", pub.category);
        Assert.Equal("25 km", pub.distance_text);
        Assert.Equal(25m, pub.distance_km);
        Assert.Equal("Bay of Bengal", pub.note);
        Assert.Equal("/api/Files/Get?id=128", pub.image_url);
        Assert.Equal(3, pub.sort_order);
    }

    [Fact]
    public void Migration_IsIdempotentAndDefinesAllCategories()
    {
        var path = FindRepoFile(Path.Combine("Database", "migrations", "create_organisation_location_nearby_place.sql"));
        var sql = File.ReadAllText(path);
        Assert.Contains("CREATE TABLE IF NOT EXISTS organisation_location_nearby_place", sql);
        Assert.Contains("CREATE INDEX IF NOT EXISTS idx_org_loc_nearby_place_location", sql);
        foreach (var category in OrganisationNearbyPlaceService.Categories)
            Assert.Contains("'" + category + "'", sql);
    }

    [Fact]
    public void SampleSeed_TargetsNapzAndIsMarkedAsSample()
    {
        var path = FindRepoFile(Path.Combine("Database", "migrations", "seed_sample_nearby_places_org35_loc37.sql"));
        var sql = File.ReadAllText(path);
        Assert.Contains("SAMPLE DATA", sql);
        Assert.Contains("NOT run automatically", sql);
        Assert.Contains("SELECT 35, 37", sql);
        Assert.Contains("NOT EXISTS", sql);
    }

    static string FindRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(relative);
    }
}
