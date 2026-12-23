using System.Windows.Media.Imaging;

namespace Triptych;

// Url leads to the institution or artist's page. Files are the pictures that
// "Use this artwork" can download. Previews are small, embedded
// reference images. They never become photo-library entries or render inputs.
internal enum LayoutExample { None, Ultrawide, Dual, Landscape, Triple }

internal sealed record Destination(string Name, string Url, string Hint, LayoutExample Example = LayoutExample.None);

internal sealed record Gallery(string Name, string Section, string Description,
    string? Cover, params Destination[] Links);

// Listed from smallest to largest. Bytes is the download size, or 0 when the source doesn't say.
internal sealed record ArtFile(string Url, int Width, int Height, long Bytes)
{
    public const long Large = 10_000_000;
    public string Megabytes => Bytes <= 0 ? "size unknown" : Bytes < 1_000_000 ? "under 1 MB" : $"{Bytes / 1e6:0} MB";
    public string Label => $"{Width} × {Height} px  ·  {Megabytes}";
}

internal sealed record Artwork(string Key, Gallery Gallery, string Title, string Credit,
    string Url, string Keywords, ArtFile[] Files, string? SizeNote = null, BitmapSource? Thumbnail = null)
{
    public int Width => Files[^1].Width;
    public int Height => Files[^1].Height;
    public string Dimensions => $"{Width} × {Height}";
    // Only museum search results carry a thumbnail. Catalog previews are built into the app.
    public bool Online => Thumbnail != null;
    public BitmapSource Preview => Thumbnail ?? new BitmapImage(new Uri(Catalog.Preview(Key)));
    public string Attribution => Gallery == Catalog.Eso ? $"{Credit}  ·  CC BY 4.0" : Credit;
}

internal static class Catalog
{
    public static string Preview(string key) => $"pack://application:,,,/Triptych;component/Discovery/Previews/{key}.jpg";

    public static string Caption(string url)
    {
        if (Works.FirstOrDefault(w => w.Url == url) is { } work) return $"{work.Title}  ·  {work.Gallery.Name}";
        foreach (var gallery in Galleries)
            foreach (var link in gallery.Links)
                if (link.Url == url) return gallery.Links.Length > 1 ? $"{gallery.Name}  ·  {link.Name}" : link.Name;
        return WebLinks.Caption(url);
    }

    private const string Art = "Museums & archives";
    private const string Photo = "Photography & space";
    private const string Digital = "Digital art";

    public static readonly Gallery Met = new("The Met", Art,
        "Japanese woodblock prints, paintings and illustrated manuscripts.", "wave",
        new Destination("The Met Open Access", "https://www.metmuseum.org/art/collection/search?showOnly=openAccess", "Look for the public domain label and Download Image."));
    public static readonly Gallery Rijks = new("Rijksmuseum", Art,
        "Dutch landscapes, portraits and candlelit interiors.", "night-watch",
        new Destination("Rijksmuseum", "https://www.rijksmuseum.nl/en/collection", "Explore the collection and select Download image on a work."));
    public static readonly Gallery National = new("National Gallery of Art", Art,
        "Impressionist gardens, American seascapes and landscapes.", "footbridge",
        new Destination("National Gallery of Art", "https://www.nga.gov/artworks", "Find a work with a Download link on its page."));
    public static readonly Gallery Cleveland = new("Cleveland Museum of Art", Art,
        "East Asian landscapes, ink painting and folding screens.", "mist",
        new Destination("Cleveland Museum of Art", "https://www.clevelandart.org/art/collection/search?open_access=1", "Try the Open Access filter and search for folding screens."));
    public static readonly Gallery Review = new("Public Domain Review", Art,
        "Botanical plates, celestial maps and vintage illustrations.", "saturn",
        new Destination("The Public Domain Review", "https://publicdomainreview.org/collections/images/", "Follow the source credit for higher resolution scans."));
    public static readonly Gallery Travel = new("Travel Posters", Art,
        "National parks and travel advertising from the Library of Congress.", "yellow",
        new Destination("Library of Congress · Travel Posters", "https://www.loc.gov/free-to-use/travel-posters", "Open a poster and choose a download size on its record."));
    public static readonly Gallery Eso = new("ESO Top 100", Photo,
        "Nebulae, astronomical discoveries and panoramas of the night sky.", "carina",
        new Destination("ESO Top 100 Images", "https://www.eso.org/public/images/archive/top100/", "Look for Large JPEG under Image Formats."));
    public static readonly Gallery Earth = new("Earth as Art", Photo,
        "Abstract satellite images from the U.S. Geological Survey.", "cubism",
        new Destination("USGS · Earth as Art", "https://eros.usgs.gov/media-gallery/earth-as-art", "Choose an image, then extract the JPG from its downloaded ZIP file."));
    public static readonly Gallery Nasa = new("Visions of the Future", Photo,
        "NASA JPL’s illustrated travel posters for distant planets and moons.", "mars",
        new Destination("NASA JPL · Visions of the Future", "https://www.jpl.nasa.gov/galleries/visions-of-the-future/", "Choose a destination and look for the full-size poster."));
    public static readonly Gallery Panoramas = new("Panoramic Photographs", Photo,
        "Historic city skylines and sweeping views from the Library of Congress.", "golden",
        new Destination("Library of Congress · Panoramic Photographs", "https://www.loc.gov/collections/panoramic-photographs/about-this-collection/", "Explore the collection and choose a large scan on the photograph’s record."));
    public static readonly Gallery Deviant = new("DeviantArt", Digital,
        "Explore artists’ galleries and favorites. Look for the artist’s download arrow and check their terms.", null,
        new("Ultrawide", "https://www.deviantart.com/tag/ultrawide", "Wide illustrations and scenes for a single ultrawide.", LayoutExample.Ultrawide),
        new("Dual screen", "https://www.deviantart.com/tag/dualscreen", "Artwork designed to stretch across a pair of displays.", LayoutExample.Dual),
        new("4K wallpapers", "https://www.deviantart.com/tag/4kwallpaper", "High-resolution paintings and digital environments.", LayoutExample.Landscape));
    public static readonly Gallery Fusion = new("WallpaperFusion", Digital,
        "Browse wallpapers by monitor count. Check the full image dimensions against your display layout.", null,
        new("Dual-monitor images", "https://www.wallpaperfusion.com/Search/?Monitors=2", "Wide landscapes and artwork for two displays.", LayoutExample.Dual),
        new("Triple-monitor images", "https://www.wallpaperfusion.com/Search/?Monitors=3", "Panoramas designed for a three-display desktop.", LayoutExample.Triple));

    public static readonly Gallery[] Galleries =
        [Met, Rijks, National, Cleveland, Review, Travel, Eso, Earth, Nasa, Panoramas, Deviant, Fusion];

    // Pixel dimensions refer to the file available at the source, never the bundled preview.
    public static readonly Artwork[] Works =
    [
        new("wave", Met, "The Great Wave", "Katsushika Hokusai",
            "https://www.metmuseum.org/art/collection/search/45434",
            "Under the Wave off Kanagawa Japan ocean blue ukiyo-e Fuji",
            [new("https://images.metmuseum.org/CRDImages/as/original/DP130155.jpg", 3859, 2594, 2355754)]),
        new("shower", Met, "Sudden Shower over Shin-Ōhashi Bridge", "Utagawa Hiroshige",
            "https://www.metmuseum.org/art/collection/search/55433",
            "Edo rain Japan woodblock vertical portrait",
            [new("https://images.metmuseum.org/CRDImages/as/original/DP130156.jpg", 2650, 3860, 3043911)]),
        new("mist", Cleveland, "Eight Views of Xiao-Xiang", "Japan, Momoyama period",
            "https://www.clevelandart.org/art/2015.483",
            "folding screen ink mist mountain ultrawide",
            [new("https://openaccess-cdn.clevelandart.org/2015.483/2015.483_print.jpg", 3400, 1348, 1401627),
             new("https://openaccess-cdn.clevelandart.org/2015.483/2015.483_full.tif", 17025, 6751, 344842368)]),
        new("atacama", Eso, "Atacama Desert Panorama", "D. Schreiner and S. Degezelle/ESO",
            "https://www.eso.org/public/images/img_2303/",
            "Chile desert dual screen span landscape",
            [new("https://cdn.eso.org/images/publicationjpg/img_2303.jpg", 4000, 977, 3429076),
             new("https://cdn.eso.org/images/large/img_2303.jpg", 13414, 3276, 51406115)]),
        new("paranal", Eso, "Milky Way over Paranal", "A. Ghizzi Panizza/ESO",
            "https://www.eso.org/public/images/_DSC7187-Pano-CC/",
            "Paranal panorama night sky galaxy Chile ultrawide span",
            [new("https://cdn.eso.org/images/publicationjpg/_DSC7187-Pano-CC.jpg", 4000, 1366, 2275834),
             new("https://cdn.eso.org/images/large/_DSC7187-Pano-CC.jpg", 11454, 3912, 15592960)]),
        new("night-watch", Rijks, "The Night Watch", "Rembrandt van Rijn",
            "https://www.rijksmuseum.nl/en/collection/SK-C-5",
            "Dutch masters Amsterdam painting",
            [new("https://iiif.micr.io/PJEZO/full/4800,/0/default.jpg", 4800, 3985, 2533793)]),
        new("breeze", National, "Breezing Up (A Fair Wind)", "Winslow Homer",
            "https://www.nga.gov/artworks/30228-breezing-fair-wind",
            "sailboat sea ocean sky",
            [new("https://api.nga.gov/iiif/406b5d56-d196-4bb0-b2e0-5a2f6fd52d0a/full/!4096,4096/0/default.jpg", 4096, 2578, 3318805)]),
        new("garden", National, "The Artist’s Garden at Vétheuil", "Claude Monet",
            "https://www.nga.gov/artworks/52189-artists-garden-vetheuil",
            "sunflowers summer France Impressionism",
            [new("https://api.nga.gov/iiif/9fc88734-2f9a-4da8-8d46-2b570b201223/full/!4096,4096/0/default.jpg", 3273, 4096, 6476018)]),
        new("terrace", National, "Minerva Terrace, Yellowstone", "Thomas Moran",
            "https://www.nga.gov/artworks/156720-minerva-terrace-yellowstone",
            "national park American landscape",
            [new("https://api.nga.gov/iiif/0f3113fd-1ec1-492e-bdff-b9367a07ceb0/full/!4096,4096/0/default.jpg", 3265, 4096, 3916504)]),
        new("footbridge", National, "The Japanese Footbridge", "Claude Monet",
            "https://www.nga.gov/artworks/74796-japanese-footbridge",
            "pond green water lilies garden Giverny",
            [new("https://api.nga.gov/iiif/0b9cefb5-1ee4-401a-8154-8d4039191a28/full/!4096,4096/0/default.jpg", 4096, 3302, 6352514)]),
        new("saturn", Review, "The Planet Saturn", "Étienne Léopold Trouvelot · NYPL",
            "https://publicdomainreview.org/collection/the-trouvelot-astronomical-drawings-1882/",
            "1882 planets astronomy lithograph retro science",
            [new("https://pdr-assets.b-cdn.net/collections/the-trouvelot-astronomical-drawings-1882/31528821821_fecea78c4c_b.jpg", 950, 786, 88467)], "Page image. See the library source for larger scans."),
        new("yellow", Travel, "Yellowstone National Park", "Library of Congress",
            "https://www.loc.gov/resource/ppmsca.13399/",
            "geyser vintage travel poster USA WPA",
            [new("https://tile.loc.gov/storage-services/service/pnp/ppmsca/13300/13399v.jpg", 756, 1024, 139771),
             new("https://tile.loc.gov/storage-services/master/pnp/ppmsca/13300/13399u.tif", 4256, 5767, 73642714)]),
        new("carina", Eso, "The Carina Nebula", "ESO/J. Emerson/M. Irwin/J. Lewis",
            "https://www.eso.org/public/images/eso1828a/",
            "infrared space stars sky",
            [new("https://cdn.eso.org/images/publicationjpg/eso1828a.jpg", 3744, 4000, 12042906),
             new("https://cdn.eso.org/images/large/eso1828a.jpg", 11800, 12608, 71086129)]),
        new("black-hole", Eso, "First Image of a Black Hole", "EHT Collaboration",
            "https://www.eso.org/public/images/eso1907a/",
            "astronomy M87 orange dark minimalist space",
            [new("https://cdn.eso.org/images/publicationjpg/eso1907a.jpg", 4000, 2330, 413166),
             new("https://cdn.eso.org/images/large/eso1907a.jpg", 7416, 4320, 8043007)]),
        new("cubism", Earth, "Deep Blue Cubism", "USGS · Landsat 8",
            "https://eros.usgs.gov/media-gallery/earth-as-art/6/deep-blue-cubism",
            "satellite abstract purple",
            [new("https://edcintl.cr.usgs.gov/downloads/sciweb1/shared/co/media_gallery/earth_art/deep-blue-cubism_jpg.zip", 3900, 4200, 16093668)]),
        new("fanned", Earth, "Fanned Out", "USGS · Landsat 8",
            "https://eros.usgs.gov/media-gallery/earth-as-art/6/fanned-out",
            "satellite abstract pink green",
            [new("https://edcintl.cr.usgs.gov/downloads/sciweb1/shared/co/media_gallery/earth_art/fanned-out_jpg.zip", 3900, 4200, 15698668)]),
        new("mars", Nasa, "Mars", "Courtesy NASA/JPL-Caltech",
            "https://www.jpl.nasa.gov/images/mars-jpl-travel-poster/",
            "retro red space planets sci-fi",
            [new("https://d2pn8kiwq2w21t.cloudfront.net/original_images/mars.jpg", 2607, 3887, 1823075)]),
        new("golden", Panoramas, "San Francisco, 1912", "Attributed to Gabriel Moulin · Library of Congress",
            "https://www.loc.gov/resource/pan.6a35716/",
            "California historical skyline panorama city black and white",
            [new("https://tile.loc.gov/storage-services/service/pnp/pan/6a35000/6a35700/6a35716r.jpg", 4017, 420, 676942),
             new("https://tile.loc.gov/storage-services/master/pnp/pan/6a35000/6a35700/6a35716u.tif", 7154, 748, 16060010)])
    ];
}
