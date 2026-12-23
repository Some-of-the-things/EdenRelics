using Google.Apis.Auth;

namespace Eden_Relics_BE.Services;

/// <summary>Checks a Google sign-in token's signature and audience. Behind an interface so tests can stand in for Google.</summary>
public interface IGoogleTokenVerifier
{
    /// <summary>Throws if the token isn't valid for this shop.</summary>
    Task<GoogleJsonWebSignature.Payload> VerifyAsync(string idToken, string clientId);
}

public class GoogleTokenVerifier : IGoogleTokenVerifier
{
    public Task<GoogleJsonWebSignature.Payload> VerifyAsync(string idToken, string clientId) =>
        GoogleJsonWebSignature.ValidateAsync(idToken, new GoogleJsonWebSignature.ValidationSettings { Audience = [clientId] });
}
