using System.Collections.ObjectModel;
using mqttMultimeter.Common;
using mqttMultimeter.Services.Mqtt.Auth;
using ReactiveUI;

namespace mqttMultimeter.Pages.Connection;

public sealed class OAuth2OptionsViewModel : BaseViewModel
{
    EnumViewModel<OAuth2GrantType> _selectedGrantType;
    EnumViewModel<OAuth2TokenTarget> _selectedTokenTarget;
    EnumViewModel<OAuth2ClientAuthMethod> _selectedClientAuthMethod;
    OAuth2TokenSnapshot? _activeToken;

    public OAuth2OptionsViewModel()
    {
        GrantTypes.Add(new EnumViewModel<OAuth2GrantType>("Disabled", OAuth2GrantType.None));
        GrantTypes.Add(new EnumViewModel<OAuth2GrantType>("Client Credentials (RFC 6749)", OAuth2GrantType.ClientCredentials));
        GrantTypes.Add(new EnumViewModel<OAuth2GrantType>("Resource Owner Password", OAuth2GrantType.Password));
        GrantTypes.Add(new EnumViewModel<OAuth2GrantType>("Static / External JWT", OAuth2GrantType.StaticToken));
        _selectedGrantType = GrantTypes[0];

        TokenTargets.Add(new EnumViewModel<OAuth2TokenTarget>("MQTT Password", OAuth2TokenTarget.MqttPassword));
        TokenTargets.Add(new EnumViewModel<OAuth2TokenTarget>("MQTT 5.0 OAUTHBEARER (RFC 7628)", OAuth2TokenTarget.OAuthBearerEnhancedAuth));
        TokenTargets.Add(new EnumViewModel<OAuth2TokenTarget>("MQTT 5.0 JWT Enhanced Auth", OAuth2TokenTarget.JwtEnhancedAuth));
        TokenTargets.Add(new EnumViewModel<OAuth2TokenTarget>("WebSocket Authorization: Bearer", OAuth2TokenTarget.WebSocketAuthorizationHeader));
        _selectedTokenTarget = TokenTargets[0];

        ClientAuthMethods.Add(new EnumViewModel<OAuth2ClientAuthMethod>("HTTP Basic Header (client_secret_basic)", OAuth2ClientAuthMethod.ClientSecretBasic));
        ClientAuthMethods.Add(new EnumViewModel<OAuth2ClientAuthMethod>("Form Body (client_secret_post)", OAuth2ClientAuthMethod.ClientSecretPost));
        _selectedClientAuthMethod = ClientAuthMethods[0];
    }

    public ObservableCollection<EnumViewModel<OAuth2GrantType>> GrantTypes { get; } = [];

    public EnumViewModel<OAuth2GrantType> SelectedGrantType
    {
        get => _selectedGrantType;
        set
        {
            if (this.RaiseAndSetIfChanged(ref _selectedGrantType, value) != value)
            {
                return;
            }

            this.RaisePropertyChanged(nameof(IsEnabled));
            this.RaisePropertyChanged(nameof(IsTokenEndpointVisible));
            this.RaisePropertyChanged(nameof(IsStaticTokenVisible));
            this.RaisePropertyChanged(nameof(IsProactiveReAuthVisible));
        }
    }

    public ObservableCollection<EnumViewModel<OAuth2TokenTarget>> TokenTargets { get; } = [];

    public EnumViewModel<OAuth2TokenTarget> SelectedTokenTarget
    {
        get => _selectedTokenTarget;
        set
        {
            if (this.RaiseAndSetIfChanged(ref _selectedTokenTarget, value) != value)
            {
                return;
            }

            this.RaisePropertyChanged(nameof(IsProactiveReAuthVisible));
        }
    }

    public ObservableCollection<EnumViewModel<OAuth2ClientAuthMethod>> ClientAuthMethods { get; } = [];

    public EnumViewModel<OAuth2ClientAuthMethod> SelectedClientAuthMethod
    {
        get => _selectedClientAuthMethod;
        set => this.RaiseAndSetIfChanged(ref _selectedClientAuthMethod, value);
    }

    public bool IsEnabled => SelectedGrantType.Value != OAuth2GrantType.None;

    public bool IsTokenEndpointVisible => SelectedGrantType.Value is OAuth2GrantType.ClientCredentials or OAuth2GrantType.Password;

    public bool IsStaticTokenVisible => SelectedGrantType.Value == OAuth2GrantType.StaticToken;

    public bool IsProactiveReAuthVisible =>
        IsTokenEndpointVisible &&
        SelectedTokenTarget.Value is OAuth2TokenTarget.OAuthBearerEnhancedAuth or OAuth2TokenTarget.JwtEnhancedAuth;

    public string TokenEndpoint
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ClientId
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ClientSecret
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool SaveClientSecret
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Scope
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Audience
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string StaticToken
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool SaveStaticToken
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool ProactiveReAuthenticate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public int RefreshLeadSeconds
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 60;

    /// <summary>
    /// Memory-only token snapshot (never serialized or stored on disk).
    /// </summary>
    public OAuth2TokenSnapshot? ActiveToken
    {
        get => _activeToken;
        set
        {
            this.RaiseAndSetIfChanged(ref _activeToken, value);
            this.RaisePropertyChanged(nameof(HasActiveToken));
            RefreshCountdown();
        }
    }

    public bool HasActiveToken => _activeToken is not null;

    public string TokenStatusText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "No token acquired (memory-only cache)";

    public bool IsTokenValid
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsTokenWarning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsTokenError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? LastError
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasLastError));
        }
    }

    public bool HasLastError => !string.IsNullOrWhiteSpace(LastError);

    public void RefreshCountdown(DateTimeOffset? nowUtc = null)
    {
        var token = _activeToken;
        if (token is null)
        {
            TokenStatusText = "No token acquired (memory-only cache)";
            IsTokenValid = false;
            IsTokenWarning = false;
            IsTokenError = false;
            return;
        }

        var now = nowUtc ?? DateTimeOffset.UtcNow;
        if (!token.ExpiresAtUtc.HasValue)
        {
            TokenStatusText = $"{token.TokenType} token active (no expiry)";
            IsTokenValid = true;
            IsTokenWarning = false;
            IsTokenError = false;
            return;
        }

        var remaining = token.ExpiresAtUtc.Value - now;
        if (remaining <= TimeSpan.Zero)
        {
            TokenStatusText = $"Token expired {JwtInspectionResult.FormatDuration(-remaining)} ago";
            IsTokenValid = false;
            IsTokenWarning = false;
            IsTokenError = true;
            return;
        }

        var lead = TimeSpan.FromSeconds(Math.Max(15, RefreshLeadSeconds));
        TokenStatusText = $"Token active · Expires in {JwtInspectionResult.FormatDuration(remaining)}";
        IsTokenWarning = remaining <= lead;
        IsTokenValid = !IsTokenWarning;
        IsTokenError = false;
    }

    public OAuth2TokenRequest ToRequest(
        string userName,
        string resolvedPassword,
        Func<string, string> resolveSecret) => new(
            GrantType: SelectedGrantType.Value,
            TokenEndpoint: TokenEndpoint,
            ClientId: ClientId,
            ClientSecret: resolveSecret(ClientSecret),
            Scope: Scope,
            Audience: Audience,
            UserName: userName,
            Password: resolvedPassword,
            StaticToken: resolveSecret(StaticToken),
            ClientAuthMethod: SelectedClientAuthMethod.Value,
            RefreshLeadSeconds: RefreshLeadSeconds);
}
