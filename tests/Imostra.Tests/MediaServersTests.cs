using Imostra.Media;

namespace Imostra.Tests;

// A media server's items (docs/plans/22-PLAN-media-server.md 3.1, 3.2): the addresses the shell gives, the server's
// answers. The answers are shaped as a Synology media server's (DLNA), with other names and addresses.
public class MediaServersTests
{
    const string Device = "uuid:001132e0-ecb1-0011-b1ec-b1ece0321100";

    [Fact]
    public void AnItemsAddressGivesItsDeviceAndObject()
    {
        Assert.Equal((Device, "32$@167723"),
            MediaServers.Parse($"dlna-playsingle://{Device}?sid=urn:upnp-org:serviceId:ContentDirectory&iid=32$@167723"));
        Assert.Equal((Device, "32$11976"),
            MediaServers.Parse($"dlna-playcontainer://{Device}?sid=urn:upnp-org:serviceId:ContentDirectory&cid=32$11976"));
        Assert.Null(MediaServers.Parse(@"C:\Pictures\a.jpg"));
        Assert.True(MediaServers.IsItem($"dlna-playsingle://{Device}?iid=1"));
        Assert.False(MediaServers.IsItem($"dlna-playcontainer://{Device}?cid=1"));
    }

    [Fact]
    public void AFoldersShellPathGivesItsContainer()
    {
        const string pc = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        Assert.Equal((Device, "32$11976"), MediaServers.ContainerOf($@"{pc}\{Device}\32\32$11976"));
        Assert.Equal((Device, "26$8780"), MediaServers.ContainerOf($@"{pc}\{Device}\21\26\26$8780"));
        Assert.Equal((Device, "0"), MediaServers.ContainerOf($@"{pc}\{Device}"));
        Assert.Null(MediaServers.ContainerOf(@"\\server\share\folder"));
    }

    [Fact]
    public void ABrowseAnswerGivesEachItemsAddressAndKind()
    {
        const string didl = """
            <DIDL-Lite xmlns="urn:schemas-upnp-org:metadata-1-0/DIDL-Lite/" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:upnp="urn:schemas-upnp-org:metadata-1-0/upnp/">
            <container id="26$1" parentID="26" restricted="1"><dc:title>An album</dc:title></container>
            <item id="26$8$@8" parentID="26$8" restricted="1"><dc:title>A song</dc:title><upnp:class>object.item.audioItem.musicTrack</upnp:class>
            <upnp:album>An album</upnp:album><upnp:artist>A player</upnp:artist><dc:creator>A player</dc:creator><upnp:originalTrackNumber>5</upnp:originalTrackNumber>
            <res protocolInfo="http-get:*:audio/mpeg:*" size="3215695" duration="0:03:20.000">http://10.0.0.5:50002/m/NDLNA/8.mp3</res></item>
            <item id="32$@9" parentID="32$7" restricted="1"><dc:title>IMG_1</dc:title><upnp:class>object.item.imageItem.photo</upnp:class>
            <res protocolInfo="http-get:*:image/jpeg:*" resolution="4000x1800" size="2714165">http://10.0.0.5:50002/p/NDLNA/9.jpg</res></item>
            <item id="99" parentID="1" restricted="1"><dc:title>A text</dc:title><res protocolInfo="http-get:*:text/plain:*">http://10.0.0.5:50002/t/99.txt</res></item>
            </DIDL-Lite>
            """;
        var soap = $"""
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>
            <u:BrowseResponse xmlns:u="urn:schemas-upnp-org:service:ContentDirectory:1"><Result>{System.Security.SecurityElement.Escape(didl)}</Result>
            <NumberReturned>3</NumberReturned><TotalMatches>4</TotalMatches></u:BrowseResponse></s:Body></s:Envelope>
            """;
        var (items, total) = MediaServers.ParseBrowse(soap);
        Assert.Equal(4, total);
        Assert.Equal(["26$8$@8", "32$@9"], items.Select(i => i.Id));   // the container and the text left out
        var song = items[0].Item;
        Assert.Equal(("audio", ".mp3", "audio/mpeg", "http://10.0.0.5:50002/m/NDLNA/8.mp3", 3215695L), (song.Kind, song.Ext, song.Mime, song.Url, song.Size));
        Assert.Equal(("An album", "A player", 5, "A song"), (song.Album, song.Artist, song.Track, song.Title));
        Assert.Equal(("image", ".jpg"), (items[1].Item.Kind, items[1].Item.Ext));
    }

    [Fact]
    public void ADescriptionGivesTheDeviceAndItsContentDirectory()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <root xmlns="urn:schemas-upnp-org:device-1-0"><device><deviceType>urn:schemas-upnp-org:device:MediaServer:1</deviceType>
            <UDN>uuid:001132E0-ECB1-0011-B1EC-B1ECE0321100</UDN><serviceList>
            <service><serviceType>urn:schemas-upnp-org:service:ConnectionManager:1</serviceType><controlURL>/ConnectionManager/control</controlURL></service>
            <service><serviceType>urn:schemas-upnp-org:service:ContentDirectory:1</serviceType><controlURL>/ContentDirectory/control</controlURL></service>
            </serviceList></device></root>
            """;
        Assert.Equal((Device, "http://10.0.0.5:50001/ContentDirectory/control"),
            MediaServers.ParseDescription(xml, "http://10.0.0.5:50001/desc/device.xml"));
    }

    [Fact]
    public void TheKindComesFromTheTypeElseTheExtension()
    {
        Assert.Equal("video", MediaServers.KindOf("video/mpeg", ".mts"));
        Assert.Equal("audio", MediaServers.KindOf(null, ".flac"));
        Assert.Null(MediaServers.KindOf("text/plain", ".txt"));
    }

    // A media server's items pasted (3.4): the clipboard's Shell IDList Array read as the parent's offset and each item's;
    // what is no such array gives none.
    [Fact]
    public void AShellIdListArrayGivesItsOffsets()
    {
        // Two items: count 2, three offsets (parent, item 1, item 2), then the ID lists (each ending in a 2-byte zero).
        var cida = new byte[16 + 6];
        BitConverter.GetBytes(2u).CopyTo(cida, 0);
        BitConverter.GetBytes(16).CopyTo(cida, 4);
        BitConverter.GetBytes(18).CopyTo(cida, 8);
        BitConverter.GetBytes(20).CopyTo(cida, 12);
        Assert.Equal([16, 18, 20], Imostra.Frame.Shell.ShellClipboard.CidaOffsets(cida));
        Assert.Empty(Imostra.Frame.Shell.ShellClipboard.CidaOffsets([1, 0, 0, 0, 4, 0, 0, 0]));   // an offset into the header
        Assert.Empty(Imostra.Frame.Shell.ShellClipboard.CidaOffsets([9, 0, 0, 0, 0, 0, 0, 0]));   // more items than room
        Assert.Empty(Imostra.Frame.Shell.ShellClipboard.CidaOffsets([]));
    }
}
