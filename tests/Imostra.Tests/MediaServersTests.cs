using Imostra.Media;

namespace Imostra.Tests;

// A media server's items (docs/plans/executed/22-PLAN-media-server.md 3.1, 3.2): the addresses the shell gives, the server's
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
            <item id="32$@9" parentID="32$7" restricted="1"><dc:title>IMG_1</dc:title><upnp:class>object.item.imageItem.photo</upnp:class><dc:date>2025-02-24T08:54:20</dc:date>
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
        Assert.Equal(("2025-02-24T08:54:20", "4000x1800"), (items[1].Item.Date, items[1].Item.Resolution));
    }

    // A picture whose own details are not read yet (3.3): the server's date to the second and its size; no camera, so
    // every such picture is of one camera.
    [Fact]
    public void WhatTheServerSaysStandsInForAPicturesDetails()
    {
        var item = new MediaServers.Item("image", ".jpg", "image/jpeg", "http://x/9.jpg", 1, null, null, null, Date: "2025-02-24T08:54:20", Resolution: "4000x1800");
        var p = MediaServers.ServerDetails(item);
        Assert.Equal(new DateTimeOffset(new DateTime(2025, 2, 24, 8, 54, 20, DateTimeKind.Local)).ToUnixTimeMilliseconds(), p[Bursts.Taken].Raw);
        Assert.True(p[Bursts.Taken].Date);
        Assert.Equal((4000d, 1800d), (p[Bursts.Width].Raw!.Value, p[Bursts.Height].Raw!.Value));
        Assert.False(p.ContainsKey(Bursts.Make));
        Assert.False(p.ContainsKey(SubSec.Name));
        Assert.Empty(MediaServers.ServerDetails(item with { Date = null, Resolution = "odd" }));
    }

    // A fetched picture's own details (3.3): date taken with its fraction, camera, size; each name there, a lacking one
    // without a value.
    [Fact]
    public void APicturesOwnDetailsComeFromItsExif()
    {
        using var picture = new System.Drawing.Bitmap(30, 20);
        void Tag(int id, string text)
        {
            var item = (System.Drawing.Imaging.PropertyItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(System.Drawing.Imaging.PropertyItem));
            item.Id = id;
            item.Type = 2;   // ASCII
            item.Value = System.Text.Encoding.ASCII.GetBytes(text + "\0");
            item.Len = item.Value.Length;
            picture.SetPropertyItem(item);
        }
        Tag(0x010F, "Panasonic");
        Tag(0x9003, "2025:02:24 08:54:20");
        Tag(0x9291, "714");
        var p = MediaServers.Exif(picture);
        Assert.Equal("Panasonic", p[Bursts.Make].Shown);
        Assert.Equal((null, null), (p[Bursts.Model].Shown, p[Bursts.Model].Raw));   // none: kept as none
        Assert.Equal(new DateTimeOffset(new DateTime(2025, 2, 24, 8, 54, 20, DateTimeKind.Local)).ToUnixTimeMilliseconds(), p[Bursts.Taken].Raw);
        Assert.Equal(0.714, p[SubSec.Name].Raw);
        Assert.Equal((30d, 20d), (p[Bursts.Width].Raw!.Value, p[Bursts.Height].Raw!.Value));
    }

    // A server item's lasting key: its device and object id, never taken for a path by the store.
    [Fact]
    public void AServerItemsKeyIsKeptAsItIs()
    {
        var key = MediaServers.KeyOf("uuid:abc", "32$@9");
        Assert.Equal("dlna:uuid:abc/32$@9", key);
        Assert.True(MediaServers.IsKey(key));
        Assert.False(MediaServers.IsKey(@"C:\photos\a.jpg"));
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

    // A video without a thumbnail (3.3): its frame 5 seconds in; a shorter one its middle; its length not known: the
    // first frame. In 100 ns.
    [Fact]
    public void AVideosFrameIsFiveSecondsInOrItsMiddle()
    {
        Assert.Equal(50_000_000L, VideoFrame.At(600_000_000));   // a minute: 5 s
        Assert.Equal(50_000_000L, VideoFrame.At(100_000_000));   // 10 s: 5 s, its middle too
        Assert.Equal(20_000_000L, VideoFrame.At(40_000_000));    // 4 s: 2 s
        Assert.Equal(0L, VideoFrame.At(0));
    }
}
