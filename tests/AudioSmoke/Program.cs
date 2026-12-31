using MandoCode.Services;

if (args.Length != 1 || !File.Exists(args[0]))
    throw new ArgumentException("Pass the path to a short MP3 (2 to 8 seconds).");

using var player = TrackPlayback.Open(args[0]);
player.SetVolume(0.05f);
player.Play();
Thread.Sleep(400);
if (player.HasEnded) throw new InvalidOperationException("Playback ended too early.");
player.Pause();
Thread.Sleep(200);
player.SetVolume(0.1f);
player.Resume();
for (int i = 0; i < 120; i++)
{
    Thread.Sleep(100);
    if (player.HasEnded)
    {
        Console.WriteLine("Playback reached end of stream.");
        return;
    }
}
throw new TimeoutException("Track did not finish.");
