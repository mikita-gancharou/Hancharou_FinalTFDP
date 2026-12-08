using NUnit.Framework;
using Racing.Race;
using UnityEngine;

/// <summary>
/// Keeps the PlayMode tests silent. They run in batch mode with graphics, and the race tests
/// spawn cars with running engines, which otherwise play through the speakers. The game sets
/// the listener volume from <see cref="RaceSetup.MasterVolume"/> whenever a menu or race
/// starts, so that is what goes to zero. Outside any namespace, so it covers every test here.
/// </summary>
[SetUpFixture]
public sealed class MuteAudio
{
    float volume;

    [OneTimeSetUp]
    public void Mute()
    {
        volume = RaceSetup.MasterVolume;
        RaceSetup.MasterVolume = 0f;
        AudioListener.volume = 0f;
        Debug.Log("PlayMode tests: audio muted.");
    }

    [OneTimeTearDown]
    public void Restore()
    {
        Debug.Log($"PlayMode tests: listener volume at the end {AudioListener.volume}.");
        RaceSetup.MasterVolume = volume;
        AudioListener.volume = volume;
    }
}
