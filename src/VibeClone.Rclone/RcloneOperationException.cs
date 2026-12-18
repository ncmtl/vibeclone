using System;

namespace VibeClone.Rclone;

/// <summary>
/// rclone could not do what was asked (compare a job's source and destination…): <see cref="Exception.Message"/> says
/// why, in French, to show the user as is.
/// </summary>
public sealed class RcloneOperationException(string message) : Exception(message);
