namespace Users.API.Models;

// Every property is nullable: a field that is missing reaches the validation of the application
// layer, which answers with the error code of spec/features/01-accounts.md §3.

/// <summary>The body of <c>POST /users</c>.</summary>
public sealed record RegisterRequest(string? Username, string? Password, string? DisplayName);

/// <summary>The body of <c>POST /auth/login</c>.</summary>
public sealed record LoginRequest(string? Username, string? Password);

/// <summary>The body of <c>PUT /users/{id}</c>.</summary>
public sealed record RenameRequest(string? DisplayName);
