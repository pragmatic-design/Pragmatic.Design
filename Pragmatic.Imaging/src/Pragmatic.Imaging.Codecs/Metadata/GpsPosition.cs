namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Where a picture was taken, from its GPS directory: latitude and longitude in degrees, south and west negative, and
///     the altitude in metres, below sea level negative, when the block gives one.
/// </summary>
public readonly record struct GpsPosition(double Latitude, double Longitude, double? Altitude);
