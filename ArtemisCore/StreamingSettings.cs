using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Artemis.Core
{
    public sealed class StreamingSettings
    {
        private const int Head = 3;
        private readonly StreamDevices streams;
        private readonly Action<SettingsGroup> open;
        private readonly ObservableCollection<SettingRow> rows = new ObservableCollection<SettingRow>();

        public StreamingSettings(StreamDevices streams, Action<SettingsGroup> open)
        {
            this.streams = streams;
            this.open = open;
            Group = new SettingsGroup("ArtemisCoreTextStreaming", rows);
            var status = SettingRow.Info("ArtemisCoreTextConnection", null, StatusText);
            status.Explain = settings => Explanation(streams.Status);
            Port = SettingRow.Entry("ArtemisCoreTextHTTPSPort", "ArtemisCoreTextStreamingHTTPSPortDescription",
                s => streams.SavedConnection().Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                s => streams.SavedConnection().Port != VibepolloClient.DefaultPort, s => ResetPort?.Invoke());
            Port.ActionLabel = () => "ArtemisCoreTextChange";
            Token = SettingRow.Entry("ArtemisCoreTextVibepolloToken", "ArtemisCoreTextStreamingVibepolloTokenDescription",
                s => TokenText(), s => !string.IsNullOrEmpty(streams.SavedConnection().ProtectedToken), s => RemoveToken?.Invoke());
            rows.Add(status);
            rows.Add(Port);
            rows.Add(Token);
        }

        public SettingsGroup Group { get; }

        public SettingRow Port { get; }

        public SettingRow Token { get; }

        public Action ResetPort { get; set; }

        public Action RemoveToken { get; set; }

        public Func<IReadOnlyList<ProfileRecord>> Profiles { get; set; }

        public void AddDevices(Action<SettingRow, int> bind)
        {
            while (rows.Count - Head < streams.Devices.Count)
            {
                var device = streams.Devices[rows.Count - Head];
                var row = SettingRow.ActionRow(() => device.Label, () => streams.Active == device ? "ArtemisCoreTextNow" : null,
                    () => open(DeviceGroup(device)));
                bind(row, rows.Count);
                rows.Add(row);
            }
        }

        private SettingsGroup DeviceGroup(StreamDevice device)
        {
            var look = SettingRow.Switch("ArtemisCoreTextStreamLook", "ArtemisCoreTextStreamingStreamLookDescription",
                s => device.StreamLook, (s, v) => { })
                .UseDeviceValue(false, value => streams.SetPreference(() => device.StreamLook = (bool)value));
            var size = SettingRow.Choice<CoverSize?>("ArtemisCoreTextCoverSize", "ArtemisCoreTextStreamingCoverSizeDescription",
                s => device.CoverSize, (s, v) => { }, new SettingOption(null, "ArtemisCoreTextAsInLibrarySettings"),
                new SettingOption(CoverSize.Small, "ArtemisCoreTextSmall"), new SettingOption(CoverSize.Medium, "ArtemisCoreTextMedium"),
                new SettingOption(CoverSize.Large, "ArtemisCoreTextLarge"))
                .UseDeviceValue(null, value => streams.SetPreference(() => device.CoverSize = (CoverSize?)value));
            var rows = new List<SettingRow> { look, size };
            var profiles = Profiles?.Invoke() ?? new ProfileRecord[0];
            if (profiles.Count >= 2)
            {
                var options = new[] { new SettingOption(null, "ArtemisCoreTextAsk") }
                    .Concat(profiles.Select(p => new SettingOption(p.Id, p.Name, () => p.Name))).ToArray();
                rows.Add(SettingRow.Choice<Guid?>("ArtemisCoreTextProfile", "ArtemisCoreTextStreamingProfileDescription",
                        s => profiles.Any(p => p.Id == device.ProfileId) ? device.ProfileId : null, (s, v) => { }, options)
                    .UseDeviceValue(null, value => streams.SetPreference(() => device.ProfileId = (Guid?)value)));
            }

            return new SettingsGroup(device.Id, rows, () => device.Label);
        }

        private string StatusText() => streams.Active == null ? StatusOf(streams.Status)
            : Words.Say("ArtemisCoreTextStreamingTo0", streams.Active.Label);

        private string TokenText()
        {
            var token = Secret.Unprotect(streams.SavedConnection().ProtectedToken, SecretPurpose.Vibepollo);
            return string.IsNullOrEmpty(token) ? "ArtemisCoreTextNoToken" : Words.Say("ArtemisCoreTextTokenAdded0", Secret.LastFour(token));
        }

        public static string Explanation(StreamStatus status)
        {
            switch (status)
            {
                case StreamStatus.NotConfigured: return "ArtemisCoreTextCreateAnAPITokenInVibepollosWebUIThenEnterItIn";
                case StreamStatus.TokenRejected: return "ArtemisCoreTextEnterANewTokenInVibepolloTokenBelow";
                case StreamStatus.CertificateRejected: return "ArtemisCoreTextEnterTheTokenAgainInVibepolloTokenBelowToCheckVibepollosCertificate";
                default: return null;
            }
        }

        public static string StatusOf(StreamStatus status)
        {
            switch (status)
            {
                case StreamStatus.NotConfigured: return "ArtemisCoreTextSetupNeeded";
                case StreamStatus.Checking: return "ArtemisCoreTextCheckingVibepollo";
                case StreamStatus.Offline: return "ArtemisCoreTextNotStreaming";
                case StreamStatus.Multiple: return "ArtemisCoreTextMultipleDevicesConnected";
                case StreamStatus.UnknownDevice: return "ArtemisCoreTextStreamingDeviceCouldNotBeIdentified";
                case StreamStatus.TokenRejected: return "ArtemisCoreTextVibepolloRejectedTheToken";
                case StreamStatus.CertificateRejected: return "ArtemisCoreTextVibepolloCertificateNeedsChecking";
                case StreamStatus.InvalidResponse: return "ArtemisCoreTextVibepolloClientListCouldNotBeRead";
                default: return "ArtemisCoreTextVibepolloIsUnavailable";
            }
        }
    }
}
