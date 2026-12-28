using FluentValidation;
using GymRatService.Common.DTOs.Exercises;
using Microsoft.AspNetCore.WebUtilities;

namespace GymRatService.API.Validators;

public class SaveCustomExerciseRequestValidator : AbstractValidator<SaveCustomExerciseRequest>
{
    public SaveCustomExerciseRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().MaximumLength(100);
        RuleFor(request => request.MainMuscle).NotNull().IsInEnum();
        RuleFor(request => request.Equipment).NotNull().IsInEnum();
        RuleFor(request => request.Note).MaximumLength(2000);
        RuleFor(request => request.YoutubeLink).MaximumLength(200).Must(BeYoutubeLink)
            .WithMessage("Enter a valid HTTPS YouTube video link.");
    }

    private static bool BeYoutubeLink(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0)
        {
            return false;
        }

        var id = uri.Host switch
        {
            "youtu.be" => uri.AbsolutePath.TrimStart('/'),
            "youtube.com" or "www.youtube.com" or "m.youtube.com" => uri.AbsolutePath switch
            {
                "/watch" => QueryHelpers.ParseQuery(uri.Query).GetValueOrDefault("v").ToString(),
                var path when path.StartsWith("/embed/", StringComparison.Ordinal) => path[7..],
                var path when path.StartsWith("/shorts/", StringComparison.Ordinal) => path[8..],
                _ => null,
            },
            _ => null,
        };

        return id is { Length: 11 } && id.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
    }
}
