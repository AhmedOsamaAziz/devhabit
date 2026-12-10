using FluentValidation;

namespace DevHabit.Api.DTOs.Tags;

public sealed class CreateTagDtoValidator : AbstractValidator<CreateTagDto>
{
    public CreateTagDtoValidator()
    {
        RuleFor(t => t.Name)
            .NotEmpty()
            .MaximumLength(10);
        
        RuleFor(t => t.Description)
            .MaximumLength(50);
    }
}