namespace DevHabit.Api.DTOs.Auth;

public sealed record TokenRequestDto(string UserId, string Email, IEnumerable<string> Roles); 