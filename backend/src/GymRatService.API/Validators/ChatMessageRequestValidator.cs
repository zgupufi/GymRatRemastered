using FluentValidation;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.Enums;
using GymRatService.Common.Settings;
using Microsoft.Extensions.Options;

namespace GymRatService.API.Validators;

public class ChatMessageRequestValidator : AbstractValidator<ChatMessageRequest>
{
    private const int MaximumHistoryContentLength = 8000;

    private const int MaximumHistoryItems = 20;

    public ChatMessageRequestValidator(IOptions<AiCoachSettings> options)
    {
        RuleFor(request => request.Message)
            .NotEmpty()
            .MaximumLength(options.Value.MaximumMessageLength);

        RuleFor(request => request.TimeZone)
            .MaximumLength(100)
            .Must(id => TimeZoneInfo.TryFindSystemTimeZoneById(id!, out _))
            .When(request => !string.IsNullOrEmpty(request.TimeZone));

        RuleFor(request => request.History)
            .Must(history => history is not { Count: > MaximumHistoryItems });

        RuleForEach(request => request.History)
            .NotNull()
            .ChildRules(item =>
            {
                item.RuleFor(historyItem => historyItem.Role)
                    .IsInEnum();

                item.RuleFor(historyItem => historyItem.Content)
                    .NotNull()
                    .MaximumLength(MaximumHistoryContentLength);

                item.RuleFor(historyItem => historyItem.Content)
                    .NotEmpty()
                    .When(historyItem => historyItem.Role == ChatRole.User);
            });
    }
}
