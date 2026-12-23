namespace Triptych;

// Url leads to the institution or artist's page. File is the full-size picture that
// "Use this artwork" downloads. Previews are small, embedded
// reference images. They never become photo-library entries or render inputs.
internal enum LayoutExample { None, Ultrawide, Dual, Landscape, Triple }

internal sealed record Destination(string Name, string Url, string Hint, LayoutExample Example = LayoutExample.None);

internal sealed record Gallery(string Name, string Section, string Description,
    string? Cover, params Destination[] Links);

internal sealed record Artwork(string Key, Gallery Gallery, string Title, string Credit,
    int Width, int Height, string Url, string File, string Keywords, string? SizeNote = null)
{
    public string Dimensions => $"{Width} × {Height}";
    public string Preview => Catalog.Preview(Key);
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
        new("wave", Met, "The Great Wave", "Katsushika Hokusai", 3859, 2594,
            "https://www.metmuseum.org/art/collection/search/45434",
            "https://images.metmuseum.org/CRDImages/as/original/DP130155.jpg",
            "Under the Wave off Kanagawa Japan ocean blue ukiyo-e Fuji"),
        new("shower", Met, "Sudden Shower over Shin-Ōhashi Bridge", "Utagawa Hiroshige", 2650, 3860,
            "https://www.metmuseum.org/art/collection/search/55433",
            "https://images.metmuseum.org/CRDImages/as/original/DP130156.jpg",
            "Edo rain Japan woodblock vertical portrait"),
        new("mist", Cleveland, "Eight Views of Xiao-Xiang", "Japan, Momoyama period", 3400, 1348,
            "https://www.clevelandart.org/art/2015.483",
            "https://openaccess-cdn.clevelandart.org/2015.483/2015.483_print.jpg",
            "folding screen ink mist mountain ultrawide", "The museum’s JPEG. Its page also has a 345 MB TIFF."),
        new("atacama", Eso, "Atacama Desert Panorama", "D. Schreiner and S. Degezelle/ESO", 13414, 3276,
            "https://www.eso.org/public/images/img_2303/",
            "https://cdn.eso.org/images/large/img_2303.jpg",
            "Chile desert dual screen span landscape"),
        new("paranal", Eso, "Milky Way over Paranal", "A. Ghizzi Panizza/ESO", 11454, 3912,
            "https://www.eso.org/public/images/_DSC7187-Pano-CC/",
            "https://cdn.eso.org/images/large/_DSC7187-Pano-CC.jpg",
            "Paranal panorama night sky galaxy Chile ultrawide span"),
        new("night-watch", Rijks, "The Night Watch", "Rembrandt van Rijn", 4800, 3985,
            "https://www.rijksmuseum.nl/en/collection/SK-C-5",
            "https://iiif.micr.io/PJEZO/full/4800,/0/default.jpg",
            "Dutch masters Amsterdam painting", "Measured at the museum’s 4800 px JPEG size."),
        new("breeze", National, "Breezing Up (A Fair Wind)", "Winslow Homer", 4096, 2578,
            "https://www.nga.gov/artworks/30228-breezing-fair-wind",
            "https://api.nga.gov/iiif/406b5d56-d196-4bb0-b2e0-5a2f6fd52d0a/full/!4096,4096/0/default.jpg",
            "sailboat sea ocean sky"),
        new("garden", National, "The Artist’s Garden at Vétheuil", "Claude Monet", 3273, 4096,
            "https://www.nga.gov/artworks/52189-artists-garden-vetheuil",
            "https://api.nga.gov/iiif/9fc88734-2f9a-4da8-8d46-2b570b201223/full/!4096,4096/0/default.jpg",
            "sunflowers summer France Impressionism"),
        new("terrace", National, "Minerva Terrace, Yellowstone", "Thomas Moran", 3265, 4096,
            "https://www.nga.gov/artworks/156720-minerva-terrace-yellowstone",
            "https://api.nga.gov/iiif/0f3113fd-1ec1-492e-bdff-b9367a07ceb0/full/!4096,4096/0/default.jpg",
            "national park American landscape"),
        new("footbridge", National, "The Japanese Footbridge", "Claude Monet", 4096, 3302,
            "https://www.nga.gov/artworks/74796-japanese-footbridge",
            "https://api.nga.gov/iiif/0b9cefb5-1ee4-401a-8154-8d4039191a28/full/!4096,4096/0/default.jpg",
            "pond green water lilies garden Giverny"),
        new("saturn", Review, "The Planet Saturn", "Étienne Léopold Trouvelot · NYPL", 950, 786,
            "https://publicdomainreview.org/collection/the-trouvelot-astronomical-drawings-1882/",
            "https://pdr-assets.b-cdn.net/collections/the-trouvelot-astronomical-drawings-1882/31528821821_fecea78c4c_b.jpg",
            "1882 planets astronomy lithograph retro science", "Page image. See the library source for larger scans."),
        new("yellow", Travel, "Yellowstone National Park", "Library of Congress", 4256, 5767,
            "https://www.loc.gov/resource/ppmsca.13399/",
            "https://tile.loc.gov/storage-services/master/pnp/ppmsca/13300/13399u.tif",
            "geyser vintage travel poster USA WPA", "Dimensions for the full-size TIFF."),
        new("carina", Eso, "The Carina Nebula", "ESO/J. Emerson/M. Irwin/J. Lewis", 11800, 12608,
            "https://www.eso.org/public/images/eso1828a/",
            "https://cdn.eso.org/images/large/eso1828a.jpg",
            "infrared space stars sky"),
        new("black-hole", Eso, "First Image of a Black Hole", "EHT Collaboration", 7416, 4320,
            "https://www.eso.org/public/images/eso1907a/",
            "https://cdn.eso.org/images/large/eso1907a.jpg",
            "astronomy M87 orange dark minimalist space"),
        new("cubism", Earth, "Deep Blue Cubism", "USGS · Landsat 8", 3900, 4200,
            "https://eros.usgs.gov/media-gallery/earth-as-art/6/deep-blue-cubism",
            "https://edcintl.cr.usgs.gov/downloads/sciweb1/shared/co/media_gallery/earth_art/deep-blue-cubism_jpg.zip",
            "satellite abstract purple"),
        new("fanned", Earth, "Fanned Out", "USGS · Landsat 8", 3900, 4200,
            "https://eros.usgs.gov/media-gallery/earth-as-art/6/fanned-out",
            "https://edcintl.cr.usgs.gov/downloads/sciweb1/shared/co/media_gallery/earth_art/fanned-out_jpg.zip",
            "satellite abstract pink green"),
        new("mars", Nasa, "Mars", "Courtesy NASA/JPL-Caltech", 2607, 3887,
            "https://www.jpl.nasa.gov/images/mars-jpl-travel-poster/",
            "https://d2pn8kiwq2w21t.cloudfront.net/original_images/mars.jpg",
            "retro red space planets sci-fi"),
        new("golden", Panoramas, "San Francisco, 1912", "Attributed to Gabriel Moulin · Library of Congress", 7154, 748,
            "https://www.loc.gov/resource/pan.6a35716/",
            "https://tile.loc.gov/storage-services/master/pnp/pan/6a35000/6a35700/6a35716u.tif",
            "California historical skyline panorama city black and white", "Dimensions for the full-size TIFF.")
    ];
}
