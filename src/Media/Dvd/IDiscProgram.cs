namespace Imostra.Media.Dvd;

/// <summary>A disc's program as the player runs it (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7, 3.12): a DVD's (Vm) or a
/// Blu-ray's HDMV program (Bluray.Hdmv). Each step gives the segment to play next, or null where the program stays (or
/// stopped: `Stopped`).</summary>
interface IDiscProgram
{
    Segment? Start();
    Segment? Ended();
    Segment? Menu(bool title);
    Segment? Select(int n, Highlight hl);
    Segment? Activate(Highlight hl);
    int SelectedButton { get; }
    bool Stopped { get; }
    /// <summary>Where the program is (a DVD's domain; Menu or Title on a Blu-ray), for the page.</summary>
    string Place { get; }
    /// <summary>The buttons shown now (a Blu-ray's change with its commands); null outside a menu.</summary>
    Highlight? Buttons(Segment seg);
    /// <summary>The buttons' picture (PNG at the segment's size), the selected one in its selected state.</summary>
    byte[]? Overlay(Segment seg);
}
