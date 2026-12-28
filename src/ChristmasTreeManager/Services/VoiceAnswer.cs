namespace ChristmasTreeManager.Services;

public sealed record VoiceAnswer(string Prompt, bool Saved = false, bool Clear = false, bool Stop = false, string? Transcript = null);
