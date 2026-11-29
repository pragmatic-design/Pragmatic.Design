using Pragmatic.Imaging.Codecs.Color;

namespace Pragmatic.Imaging.Engine;

/// <summary>
///     A profile kept with the pixels, with the intent and black-point compensation the load was asked for: what an encode
///     to a format that cannot carry the profile converts a copy to sRGB with.
/// </summary>
internal readonly record struct KeptProfile(IccProfile Profile, IccRenderingIntent Intent, bool BlackPointCompensation);
