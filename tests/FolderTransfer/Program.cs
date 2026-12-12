// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Services;

var root = Directory.CreateTempSubdirectory("runner-folder-tests-").FullName;
try
{
    var source = Directory.CreateDirectory(Path.Combine(root, "saves é")).FullName;
    var target = Path.Combine(root, "destination");
    string Slot(string folder) => Path.Combine(folder, "data", "slot.dat");
    var data = Directory.CreateDirectory(Path.Combine(source, "data")).FullName;
    Directory.CreateDirectory(Path.Combine(source, "empty"));
    File.WriteAllText(Slot(source), "player");
    var total = FolderTransfer.Measure(source);
    var quiet = new Report(_ => { });
    void Check(bool good)
    {
        if (!good) throw new Exception("Unexpected transfer result.");
    }
    void Reject(Action action)
    {
        try { action(); }
        catch (IOException) { return; }
        throw new Exception("Expected a move to be refused.");
    }

    Check(total == 6);
    Reject(() => FolderTransfer.Move(source, data, quiet, total, allowEmpty: true));
    Reject(() => FolderTransfer.Move(source, source, quiet, total));
    Reject(() => FolderTransfer.CopyThenRemove(source, target, new Report(_ => throw new IOException("Interrupted")), total));
    Check(!Directory.Exists(target) && File.ReadAllText(Slot(source)) == "player");
    var arriving = Path.Combine(source, "new.txt");
    Reject(() => FolderTransfer.CopyThenRemove(source, target, new Report(_ => File.WriteAllText(arriving, "new")), total));
    Check(!Directory.Exists(target) && File.ReadAllText(arriving) == "new" && File.ReadAllText(Slot(source)) == "player");

    var existing = Path.Combine(target, "other.txt");
    Reject(() => FolderTransfer.CopyThenRemove(source, target, new Report(_ =>
    {
        Directory.CreateDirectory(target);
        File.WriteAllText(existing, "other");
    }), total));
    Reject(() => FolderTransfer.Move(source, target, quiet, total));
    Reject(() => FolderTransfer.Move(source, target, quiet, total, allowEmpty: true));
    Check(File.ReadAllText(existing) == "other" && File.ReadAllText(Slot(source)) == "player");
    var link = Path.Combine(source, "linked");
    try { Directory.CreateSymbolicLink(link, target); }
    catch (UnauthorizedAccessException) { Console.WriteLine("Symbolic links unavailable."); }
    catch (IOException ex) when ((ex.HResult & 0xffff) == 1314) { Console.WriteLine("Symbolic links unavailable."); }
    if (Directory.Exists(link))
    {
        try
        {
            Reject(() => FolderTransfer.Measure(source));
            Reject(() => FolderTransfer.CopyThenRemove(source, Path.Combine(root, "copy"), quiet, total));
            Reject(() => FolderTransfer.Move(source, Path.Combine(link, "child"), quiet, total));
            Check(File.ReadAllText(existing) == "other");
        }
        finally { Directory.Delete(link); }
        Console.WriteLine("Linked source and destination checks passed.");
    }
    var destination = Directory.CreateDirectory(Path.Combine(root, "empty target")).FullName;
    var last = 0L;
    FolderTransfer.CopyThenRemove(source, destination, new Report(p => last = p.Done), FolderTransfer.Measure(source), true);
    Check(last == 9 && !Directory.Exists(source) && File.ReadAllText(Slot(destination)) == "player");
    Check(File.ReadAllText(Path.Combine(destination, "new.txt")) == "new" && Directory.Exists(Path.Combine(destination, "empty")));
    Check(!Directory.EnumerateDirectories(root, "*.partial").Any());
    FolderTransfer.Move(destination, source, quiet, last);
    Check(!Directory.Exists(destination) && File.ReadAllText(Slot(source)) == "player");

    // Windows lets the copy read a file that is locked for deletion. Keep the complete copy and report the original.
    using (File.Open(Slot(source), FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        try
        {
            FolderTransfer.CopyThenRemove(source, destination, quiet, last);
            throw new Exception("Expected incomplete cleanup");
        }
        catch (FolderTransfer.LeftoverException) { }
    }
    Check(File.ReadAllText(Slot(destination)) == "player" && File.ReadAllText(Slot(source)) == "player");
    Check(File.ReadAllText(Path.Combine(destination, "new.txt")) == "new" && File.ReadAllText(existing) == "other");
    Console.WriteLine("Same-volume move and staged copy, cancellation, new source files, occupied destination, cleanup failure and empty directories passed.");
}
finally { Directory.Delete(root, recursive: true); }

sealed class Report(Action<(long Done, long Total)> report) : IProgress<(long Done, long Total)>
{
    void IProgress<(long Done, long Total)>.Report((long Done, long Total) value) => report(value);
}
