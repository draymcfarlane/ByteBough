// Fills %USERPROFILE%\ByteBough-Playground with messy test files: versions, copies, duplicates, a big file and
// files dated two years back. Try ByteBough's suggestions and clean-up on these instead of your own files.
// (Not %TEMP%: ByteBough labels everything there "Windows temp files", which would hide the other groups.)
//
//   dotnet run tools/make-playground.cs
//
// Running it again resets the playground. It never touches any other folder: it takes no arguments, and it
// leaves alone a ByteBough-Playground folder it didn't make (no marker file) or one that links somewhere else.

const string PlaygroundName = "ByteBough-Playground";
const string MarkerName = ".bytebough-playground";
const int MB = 1_048_576;

var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
var root = Path.Combine(profile, PlaygroundName);
var marker = Path.Combine(root, MarkerName);

if (args.Length > 0)
{
    Console.Error.WriteLine($"make-playground takes no arguments. It only ever works in {root}");
    return 1;
}

var existing = new DirectoryInfo(root);
if (existing.Exists)
{
    // A link would make "delete the playground" reach whatever it points to.
    if (existing.Attributes.HasFlag(FileAttributes.ReparsePoint))
    {
        Console.Error.WriteLine($"{root} is a link to another folder, so it was left alone. Remove the link yourself and run this again.");
        return 1;
    }

    // Your folder holds your files: only reset a playground this tool made.
    if (!File.Exists(marker))
    {
        Console.Error.WriteLine($"{root} wasn't made by this tool, so it was left alone. Rename or move it and run this again.");
        return 1;
    }

    existing.Delete(recursive: true); // only the playground; links inside it are removed, never followed
}

Directory.CreateDirectory(root);
File.WriteAllText(marker, "Made by tools/make-playground.cs. Running it again deletes and remakes this folder.\n");
File.SetAttributes(marker, FileAttributes.Hidden);
var now = DateTime.UtcNow;
var count = 0;
long bytes = 0;

// report_v1.docx … report_v13.docx, ten days apart, v13 the newest.
for (var v = 1; v <= 13; v++)
{
    Make(@$"Documents\report_v{v}.docx", (200 + (v * 40)) * 1024, seed: 100 + v, now.AddDays(-10 * (14 - v)));
}

// The Resume variants: FINAL_real is the newest.
Make(@"Documents\Resume_final.pdf", 900 * 1024, seed: 201, now.AddDays(-40));
Make(@"Documents\Resume_final2.pdf", 950 * 1024, seed: 202, now.AddDays(-30));
Make(@"Documents\Resume_FINAL_real.pdf", 980 * 1024, seed: 203, now.AddDays(-20));

// Photo copies made by Windows ("(1)", "- Copy"), with the same contents.
Make(@"Pictures\photo.jpg", 2 * MB, seed: 301, now.AddDays(-60));
Make(@"Pictures\photo (1).jpg", 2 * MB, seed: 301, now.AddDays(-50));
Make(@"Pictures\photo - Copy.jpg", 2 * MB, seed: 301, now.AddDays(-45));

// Three identical 3 MB files in three folders.
Make(@"Downloads\holiday.mov", 3 * MB, seed: 401, now.AddDays(-90));
Make(@"Desktop\holiday.mov", 3 * MB, seed: 401, now.AddDays(-80));
Make(@"Pictures\holiday.mov", 3 * MB, seed: 401, now.AddDays(-100));

// One big file.
Make(@"Videos\big-video.mp4", 200 * MB, seed: 0, now.AddDays(-15));

// Files nobody has touched for two years.
var twoYearsAgo = now.AddYears(-2);
Make(@"Downloads\old-setup.zip", 5 * MB, seed: 501, twoYearsAgo);
Make(@"Downloads\old-notes.pdf", 400 * 1024, seed: 502, twoYearsAgo.AddDays(3));
Make(@"Downloads\old-project\notes.txt", 20 * 1024, seed: 503, twoYearsAgo.AddDays(-10));
Make(@"Downloads\old-project\data.csv", 2 * MB, seed: 504, twoYearsAgo.AddDays(-12));

Console.WriteLine($"Made {count} files ({bytes / MB} MB) in {root}");
return 0;

// Writes a file of the given size: seed 0 is all zeros, any other seed gives the same bytes every time,
// so files with one seed are exact duplicates. Then sets its dates.
void Make(string relativePath, int size, int seed, DateTime whenUtc)
{
    var path = Path.Combine(root, relativePath);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);

    var random = new Random(seed);
    var buffer = new byte[Math.Min(size, MB)];
    using (var stream = File.Create(path))
    {
        for (var left = size; left > 0; left -= buffer.Length)
        {
            if (seed != 0)
            {
                random.NextBytes(buffer);
            }

            stream.Write(buffer, 0, Math.Min(left, buffer.Length));
        }
    }

    File.SetCreationTimeUtc(path, whenUtc);
    File.SetLastWriteTimeUtc(path, whenUtc);
    File.SetLastAccessTimeUtc(path, whenUtc);
    count++;
    bytes += size;
}
