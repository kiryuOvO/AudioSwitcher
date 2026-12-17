namespace AudioSwitcher
{
    internal sealed class AudioEndpointConfig
    {
        public string Id { get; set; }
        public string Name { get; set; }
    }

    /// <summary>
    /// The two audio outputs the mute key toggles between. Persisted as JSON in
    /// %APPDATA%\AudioSwitcher\config.json. Endpoints are identified by their stable
    /// PnP endpoint ID; Name is only kept for display when the endpoint is offline.
    /// </summary>
    internal sealed class AudioConfig
    {
        public AudioEndpointConfig Primary { get; set; }
        public AudioEndpointConfig Secondary { get; set; }
    }
}
