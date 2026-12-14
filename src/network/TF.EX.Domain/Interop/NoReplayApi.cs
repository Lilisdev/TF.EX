using System;

namespace TF.EX.Domain.Interop
{
    /// <summary>Stand-in when TF.Replay is not installed (Hyperfold, 09/12: no replays in the
    /// browser). Records nothing, plays nothing back; every call is harmless.</summary>
    internal sealed class NoReplayApi : ITfReplayApi
    {
        public int ApiVersion => 0;
        public int InputStride => 0;
        public void SetRecordDriver(string ownerModName) { }
        public void AddRecordingMod(string name, string[] dataKeys, string[] dataValues) { }
        public void BeginRecording(int towerId, int mode, int versusMatchLength, string[] variants) { }
        public void AddRecord(byte[] state, int[] inputs, int frame) { }
        public void RemovePredictedRecords(int frame) { }
        public string Export() => null;
        public void ResetRecording() { }
        public void SetLocalSeat(int seat) { }
        public void SetPlayerCount(int count) { }
        public void SetSeed(int seed) { }
        public void SetArcher(int seat, int archerIndex, int archerType, bool hasWon, int score, string name) { }
        public void SetArchersFlat(int[] seats, int[] indexes, int[] types, bool[] hasWon, int[] scores, string[] names) { }
        public void SetArcherCustomIds(string[] customArcherIds) { }
        public void SetArcherSkinIds(string[] skinArcherIds) { }
        public void SetArcherStartsWithoutHat(bool?[] startsWithoutHat) { }
        public void SetArcherTeams(int[] teams) { }
        public bool IsPlayback => false;
        public int PlaybackFrame => 0;
        public int RecordCount => 0;
        public int GetLoadedReplayMode() => 0;
        public string[] GetLoadedArcherNames() => Array.Empty<string>();
        public int ConsumeNextRecordFrame() => -1;
        public int[] GetInputsAtFrame(int frame) => Array.Empty<int>();
        public byte[] GetStateAtFrame(int frame) => Array.Empty<byte>();
        public string StartPlayback(string replayFileName) => "REPLAYS ARE NOT INSTALLED";
        public void StopPlayback() { }
        public bool SeekTo(int frame) => false;
        public bool UpdatePlaybackControls() => false;
        public int GetTakeoverSeat() => -1;
        public bool IsTakeoverInProgress() => false;
        public bool IsTakeoverCapturing() => false;
        public int[] GetTakeoverInputFlat() => Array.Empty<int>();
        public void SetPlaybackStartedCallback(Action<int> onStarted) { }
        public void SetPlaybackStoppedCallback(Action onStopped) { }
        public void SetHostCallbacks(Action<bool> setInputEnabled, Action ensureFakeControllers, Action<string> notify, Func<string, string, string> launchReplay) { }
    }
}
