/// <summary>
/// Represents the current state of the AI audio guide.
/// UIManager displays the matching label on the AR canvas.
/// </summary>
public enum GuideState
{
    Scanning,   // No artifact detected yet
    Ready,      // Artifact detected, waiting for user input
    Listening,  // Microphone is active, recording user speech
    Thinking,   // Waiting for AI response
    Speaking    // Playing back AI audio response
}
