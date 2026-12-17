namespace AudioSwitcher
{
    internal sealed class ToggleResult
    {
        public bool Success { get; set; }
        public DeviceKind Kind { get; set; }
        public string Subtitle { get; set; }
        public string Title { get; set; }
    }
}
