# GeoRisk

A single-player, Risk-style strategy game on the web. Pick a country and play against 9 NPCs to conquer all 10 nations.

**Play it:** https://georiskgaming.runasp.net

## Features
- NPC opponents that explain each decision
- AI battle commentary and a help assistant (Google Gemini)
- Email sign-up with a verification code, or Google sign-in
- Anyone can watch a game live

## Tech stack
ASP.NET Core Blazor Server (C#, .NET 10), MongoDB Atlas, BCrypt, Google OAuth, Gemini API, Brevo.

## Run it locally
You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and a MongoDB database (a free Atlas cluster works).

```bash
git clone https://github.com/Musawenkosi22/GeoRisk.git
cd GeoRisk/GeoRisk/GeoRisk
dotnet user-secrets set "Mongo:ConnectionString" "your-connection-string"
```

To create an account you need either the Brevo keys or the Google keys. The Gemini key enables the AI features.

```bash
dotnet user-secrets set "Gemini:ApiKey" "your-key"            # commentary and help assistant
dotnet user-secrets set "Brevo:ApiKey" "your-key"             # sign-up emails
dotnet user-secrets set "Brevo:SenderEmail" "you@example.com" # verified Brevo sender
dotnet user-secrets set "Google:ClientId" "your-id"           # Google sign-in
dotnet user-secrets set "Google:ClientSecret" "your-secret"
```

Then start it and open the HTTPS address shown in the terminal:

```bash
dotnet run --launch-profile https
```

For Google sign-in, register `https://localhost:7248/signin-google` as a redirect URI.

## How to play
1. Create an account, click **Play** and choose your country.
2. From round 2, place 2 reinforcements for each country you own.
3. Transfer soldiers if you like, attack once (or skip), then end your turn.
4. Conquer all 10 countries to win.
