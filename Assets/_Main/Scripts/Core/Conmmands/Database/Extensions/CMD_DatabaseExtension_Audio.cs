using System;
using System.Collections;
using System.Collections.Generic;
using COMMANDS;
using UnityEngine;


using static COMMANDS.CommandLayout;

namespace COMMANDS
{
    public class CMD_DatabaseExtension_Audio : CMD_DatabaseExtension
    {

        private static string[] PARAM_SFX => new string[] { "-s", "-SFX" };
        private static string[] PARAM_VOLUME => new string[] { "-v", "-volume" };
        private static string[] PARAM_PITCH => new string[] { "-p", "-pitch" };
        private static string[] PARAM_LOOP => new string[] { "-l", "-loop" };

        private static string[] PARAM_CHANNEL => new string[] { "-c", "-channel" };
        private static string[] PARAM_IMMEDIATE => new string[] { "-i", "-immediate" };
        private static string[] PARAM_START_VOLUME => new string[] { "-sv", "-startvol" };
        private static string[] PARAM_SONG => new string[] { "-s", "-song" };
        private static string[] PARAM_AMBIENCE => new string[] { "-a", "-ambience" };
        

        new public static void Extend(CommandDatabase database)
        {
            database.AddCommand("bankcue", new Action<string>(BankAudioPlayer.Dispatch),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 1, Direct("cue", "")));

            database.AddCommand("playsfx", new Action<string[]>(PlaySFX),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg<string>("key", PARAM_SFX, null),
                    Arg("volume", PARAM_VOLUME, 1f),
                    Arg("pitch", PARAM_PITCH, 1f),
                    Arg("loop", PARAM_LOOP, false)));
            database.AddCommand("stopsfx", new Action<string>(StopSFX),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Direct("key", "")));

            database.AddCommand("playvoice", new Action<string[]>(PlayVoice),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg<string>("key", PARAM_SFX, null),
                    Arg("volume", PARAM_VOLUME, 1f),
                    Arg("pitch", PARAM_PITCH, 1f),
                    Arg("loop", PARAM_LOOP, false)));
            database.AddCommand("stopvoice", new Action<string>(StopSFX),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Direct("key", "")));

            database.AddCommand("playsong", new Action<string[]>(PlaySong),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg<string>("song", PARAM_SONG, null),
                    Arg("channel", PARAM_CHANNEL, 1, "channel index"),
                    Arg("volume", PARAM_VOLUME, 1f),
                    Arg("startVolume", PARAM_START_VOLUME, 0f),
                    Arg("pitch", PARAM_PITCH, 1f),
                    Arg("loop", PARAM_LOOP, true),
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            database.AddCommand("playambience", new Action<string[]>(PlayAmbience),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg<string>("ambience", PARAM_AMBIENCE, null),
                    Arg("channel", PARAM_CHANNEL, 0, "channel index"),
                    Arg("volume", PARAM_VOLUME, 1f),
                    Arg("startVolume", PARAM_START_VOLUME, 0f),
                    Arg("pitch", PARAM_PITCH, 1f),
                    Arg("loop", PARAM_LOOP, true),
                    Arg("immediate", PARAM_IMMEDIATE, false)));

            database.AddCommand("stopsong", new Action<string>(StopSong),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Direct("track", "1", track: true)));
            database.AddCommand("stopambience", new Action<string>(StopAmbience),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Direct("track", "0", track: true)));
        }

        private static void PlaySong(string[] data)
        {
            string filePath;
            int channel;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_SONG, out filePath);
            filePath = FilePaths.GetPathToResources(FilePaths.resources_music, filePath);

            parameters.TryGetValue(PARAM_CHANNEL, out channel, defaultValue :1);

            PlayTrack(filePath, channel, parameters);
        }

        private static void PlayAmbience(string[] data)
        {
            string filePath;
            int channel;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_AMBIENCE, out filePath);
            filePath = FilePaths.GetPathToResources(FilePaths.resources_ambience, filePath);

            parameters.TryGetValue(PARAM_CHANNEL, out channel, defaultValue: 0);

            PlayTrack(filePath, channel, parameters);
        }

        private static void PlayTrack(string filepath, int channel, CommandParameters parameters)
        {
            bool loop;
            bool immediate;
            float volumeCap;
            float startValume;
            float pitch;

            parameters.TryGetValue(PARAM_VOLUME, out volumeCap, defaultValue: 1f);

            parameters.TryGetValue(PARAM_START_VOLUME, out startValume, defaultValue: 0f);

            parameters.TryGetValue(PARAM_PITCH, out pitch, defaultValue: 1f);

            parameters.TryGetValue(PARAM_LOOP, out loop, defaultValue: true);

            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);

            AudioClip sound = Resources.Load<AudioClip>(filepath);

            if(sound == null)
            {
                Debug.LogError($"could not find the sound clip '{filepath}''");
                return;
            }

            AudioManager.instance.PlayTrack(sound, channel, loop, startValume, volumeCap, pitch, filepath);
        }

        private static void PlaySFX(string[] data)
        {
            string filepath;
            float volume, pitch;
            bool loop;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_SFX, out filepath);

            parameters.TryGetValue(PARAM_VOLUME, out volume, defaultValue:1f);

            parameters.TryGetValue(PARAM_PITCH, out pitch, defaultValue: 1f);

            parameters.TryGetValue(PARAM_LOOP, out loop, defaultValue: false);

            AudioClip sound = Resources.Load<AudioClip>(FilePaths.GetPathToResources(FilePaths.resources_SFX, filepath));

            if(sound == null)
            {
                Debug.LogError($"could not find the sound clip '{filepath}''");
                return;
            }

            AudioManager.instance.PlaySoundEffect(sound, volume: volume, pitch: pitch, loop: loop);
        }

        private static void PlayVoice(string[] data)
        {
            string filepath;
            float volume, pitch;
            bool loop;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_SFX, out filepath);

            parameters.TryGetValue(PARAM_VOLUME, out volume, defaultValue: 1f);

            parameters.TryGetValue(PARAM_PITCH, out pitch, defaultValue: 1f);

            parameters.TryGetValue(PARAM_LOOP, out loop, defaultValue: false);

            AudioClip sound = Resources.Load<AudioClip>(FilePaths.GetPathToResources(FilePaths.resources_voices, filepath));

            if (sound == null)
            {
                Debug.LogError($"could not find the sound clip '{filepath}''");
                return;
            }

            AudioManager.instance.PlayVoice(sound, volume: volume, pitch: pitch, loop: loop);
        }

        private static void StopSFX(string data)
        {
            AudioManager.instance.StopSoundEffect(data);
        }

        private static void StopTrack(string data)
        {
            if (int.TryParse(data, out int channel))
                AudioManager.instance.StopTrack(channel);
            else
                AudioManager.instance.StopTrack(data);
        }

        private static void StopSong(string data)
        {
            if (data == string.Empty)
                StopTrack("1");
            else
                StopTrack(data);
        }

        private static void StopAmbience(string data)
        {
            if (data == string.Empty)
                StopTrack("0");
            else
                StopTrack(data);
        }
    }

    
}