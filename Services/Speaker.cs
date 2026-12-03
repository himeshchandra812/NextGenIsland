using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace NextGenIsland.Services;

// Reads text aloud with the Windows voice that is already installed (Settings > Time & language > Speech).
// Nothing is downloaded and nothing leaves the PC. Used by "read my notifications".
public sealed class Speaker : IDisposable
{
    private SpeechSynthesizer? _synth;
    private MediaPlayer? _player;

    // Starts speaking and returns as soon as the audio is playing. A new call replaces whatever is being read.
    public async Task SpeakAsync(string text)
    {
        Stop();
        _synth ??= new SpeechSynthesizer();
        var stream = await _synth.SynthesizeTextToStreamAsync(text);
        var player = new MediaPlayer { Source = MediaSource.CreateFromStream(stream, stream.ContentType) };
        _player = player;
        player.Play();
    }

    public void Stop()
    {
        var player = _player;
        _player = null;
        if (player == null) return;
        try { player.Pause(); player.Dispose(); } catch { }
    }

    public void Dispose()
    {
        Stop();
        try { _synth?.Dispose(); } catch { }
        _synth = null;
    }
}
