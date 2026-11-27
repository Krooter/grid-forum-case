using Users.Application;

namespace Users.API.Models;

/// <summary>The answer of <c>POST /auth/login</c>: the token, its lifetime in seconds, and the account it is for.</summary>
public sealed record LoginResponse(string AccessToken, int ExpiresIn, AccountDto User);
