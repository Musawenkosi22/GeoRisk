using GeoRisk.Components;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using GeoRisk.Services;
using Microsoft.AspNetCore.Authentication.Google;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddHttpClient<GeoRisk.Services.CommentaryService>();
builder.Services.AddHttpClient<GeoRisk.Services.HelpService>();
builder.Services.AddHttpClient<GeoRisk.Services.BrevoMailer>();

var authBuilder = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o => { o.LoginPath = "/login"; o.ExpireTimeSpan = TimeSpan.FromDays(7); });

var googleId = builder.Configuration["Google:ClientId"];
var googleSecret = builder.Configuration["Google:ClientSecret"];
bool googleOn = !string.IsNullOrWhiteSpace(googleId) && !string.IsNullOrWhiteSpace(googleSecret)
                && !googleId.StartsWith("paste");
if (googleOn)
{
    authBuilder.AddGoogle(o =>
    {
        o.ClientId = googleId!;
        o.ClientSecret = googleSecret!;
        o.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        o.CallbackPath = "/signin-google";
    });
}
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddSingleton<UserStore>();
builder.Services.AddSingleton<GameStore>();
builder.Services.AddHostedService<GeoRisk.Services.LiveFeedService>();

builder.Services.AddSingleton<IMongoClient>(_ =>
    new MongoClient(builder.Configuration["Mongo:ConnectionString"]));
builder.Services.AddSingleton(sp =>
sp.GetRequiredService<IMongoClient>().GetDatabase("GeoRisk"));

var app = builder.Build();

app.MapGet("/ping", async (IMongoDatabase db) =>
{
    await db.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));
    return "Mongo OK";
});


if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
static async Task SignInUser(HttpContext ctx, string name)
{
    var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, name) },
        CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity),
        new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14) });
}
app.MapPost("/account/register", async (HttpContext ctx, UserStore users, BrevoMailer mail) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var name = form["username"].ToString().Trim();
    var password = form["password"].ToString();
    var confirm = form["confirm"].ToString();
    string code = "";
    var err = password != confirm ? "Passwords do not match." : users.StartSignup(name, password, out code);
    if (err != null) return Results.Redirect("/signup?error=" + Uri.EscapeDataString(err));

    if (!await SendSignupCode(mail, name, code))
        return Results.Redirect("/signup?error=" + Uri.EscapeDataString("We could not send the email. Check the address and try again."));

    return Results.Redirect("/verify?email=" + Uri.EscapeDataString(name) +
                            "&notice=" + Uri.EscapeDataString("We sent a 6-digit code to your email. It works for 10 minutes."));
}).DisableAntiforgery();

app.MapPost("/account/verify", async (HttpContext ctx, UserStore users) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var email = form["email"].ToString().Trim();
    var err = users.ConfirmSignup(email, form["code"].ToString());
    if (err != null)
        return Results.Redirect("/verify?email=" + Uri.EscapeDataString(email) +
                                "&error=" + Uri.EscapeDataString(err));
    await SignInUser(ctx, email);
    return Results.Redirect("/game");
}).DisableAntiforgery();

app.MapPost("/account/resend", async (HttpContext ctx, UserStore users, BrevoMailer mail) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var email = form["email"].ToString().Trim();
    var err = users.ResendSignupCode(email, out var code);
    if (err != null)
        return Results.Redirect("/verify?email=" + Uri.EscapeDataString(email) +
                                "&error=" + Uri.EscapeDataString(err));
    await SendSignupCode(mail, email, code);
    return Results.Redirect("/verify?email=" + Uri.EscapeDataString(email) +
                            "&notice=" + Uri.EscapeDataString("A new code is on its way."));
}).DisableAntiforgery();

static Task<bool> SendSignupCode(BrevoMailer mail, string email, string code) =>
    mail.SendAsync(email, "Verify your GeoRisk email",
        "<p>Your GeoRisk verification code is:</p>" +
        $"<p style=\"font-size:28px;font-weight:bold;letter-spacing:6px\">{code}</p>" +
        "<p>It works for 10 minutes. If it wasn't you, ignore this email.</p>");

app.MapPost("/account/login", async (HttpContext ctx, UserStore users) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var name = form["username"].ToString().Trim();
    if (!users.Validate(name, form["password"].ToString()))
        return Results.Redirect("/login?error=" + Uri.EscapeDataString("Wrong username or password."));
    await SignInUser(ctx, name);
    return Results.Redirect("/game");
}).DisableAntiforgery();

app.MapPost("/account/logout", async (HttpContext ctx) =>
{
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/");
}).DisableAntiforgery();
app.MapGet("/account/google", () =>
{
    if (!googleOn)
        return Results.Redirect("/login?error=" + Uri.EscapeDataString("Google sign-in is not set up."));
    return Results.Challenge(
        new AuthenticationProperties { RedirectUri = "/account/google-done" },
        new[] { GoogleDefaults.AuthenticationScheme });
});

app.MapGet("/account/google-done", async (HttpContext ctx, UserStore users) =>
{
    var email = ctx.User.FindFirst(ClaimTypes.Email)?.Value;
    if (string.IsNullOrWhiteSpace(email)) return Results.Redirect("/login");
    users.EnsureExternal(email);
    await SignInUser(ctx, email);
    return Results.Redirect("/game");
});
app.MapPost("/account/forgot", async (HttpContext ctx, UserStore users, BrevoMailer mail) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var email = form["username"].ToString().Trim();
    const string msg = "If that email has an account, we have sent it a 6-digit code. It works for 10 minutes.";

    if (email.Length >= 3 && users.Exists(email) && users.CanRequestReset(email))
    {
        if (users.IsExternal(email))
        {
            await mail.SendAsync(email, "Your GeoRisk sign-in",
                "<p>Your GeoRisk account uses Google sign-in, so it has no password to reset.</p>" +
                "<p>Go to the login page and click <b>Continue with Google</b>.</p>");
        }
        else
        {
            var code = users.CreateResetCode(email);
            await mail.SendAsync(email, "Your GeoRisk reset code",
                "<p>Your GeoRisk password reset code is:</p>" +
                $"<p style=\"font-size:28px;font-weight:bold;letter-spacing:6px\">{code}</p>" +
                "<p>It works for 10 minutes. If it wasn't you, ignore this email.</p>");
        }
    }
    return Results.Redirect("/reset?email=" + Uri.EscapeDataString(email) +
                            "&notice=" + Uri.EscapeDataString(msg));
}).DisableAntiforgery();

app.MapPost("/account/reset", async (HttpContext ctx, UserStore users) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var email = form["email"].ToString().Trim();
    var code = form["code"].ToString();
    var password = form["password"].ToString();
    var confirm = form["confirm"].ToString();

    var err = password != confirm ? "Passwords do not match." : users.ResetPassword(email, code, password);
    if (err != null)
        return Results.Redirect("/reset?email=" + Uri.EscapeDataString(email) +
                                "&error=" + Uri.EscapeDataString(err));

    return Results.Redirect("/login?notice=" +
                            Uri.EscapeDataString("Password updated. Log in with your new password."));
}).DisableAntiforgery();
app.Use(async (ctx, next) =>
{
    var p = ctx.Request.Path.Value?.TrimEnd('/');
    if (string.Equals(p, "/game", StringComparison.OrdinalIgnoreCase) && ctx.User.Identity?.IsAuthenticated != true)
    {
        ctx.Response.Redirect("/login?notice=" + Uri.EscapeDataString("Log in or sign up to play."));
        return;
    }
    await next();
});

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
