using GymRatService.Common.DTOs.Export;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class ExportServiceTests
{
    private readonly IUsersRepository _usersRepository = Substitute.For<IUsersRepository>();
    private readonly ISplitRepository _splitRepository = Substitute.For<ISplitRepository>();
    private readonly IExportRepository _exportRepository = Substitute.For<IExportRepository>();
    private readonly ExportService _service;

    public ExportServiceTests()
    {
        _service = new ExportService(_usersRepository, _splitRepository, _exportRepository);
    }

    [Theory]
    [InlineData("Bench", "Bench")]
    [InlineData("Bench, flat", "\"Bench, flat\"")]
    [InlineData("The \"big\" one", "\"The \"\"big\"\" one\"")]
    [InlineData("Line\r\nBreak", "\"Line\r\nBreak\"")]
    [InlineData("Line\nBreak", "\"Line\nBreak\"")]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("\tTab", "'\tTab")]
    [InlineData("\rReturn", "\"'\rReturn\"")]
    [InlineData(" =Space", " =Space")]
    [InlineData("=a,b", "\"'=a,b\"")]
    public async Task GetSetsCsvLinesAsync_EscapesTheExerciseColumn(string name, string expectedField)
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        var sessionId = Guid.CreateVersion7();
        _usersRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        StubRows(userId, new ExportSetRowDto(sessionId, new DateTimeOffset(2026, 3, 1, 9, 30, 0, TimeSpan.FromHours(2)), "Push", name, 1, 8, 60.5m, 2, 62.5m, 8, ProgressionReason.AddRep));

        // Act
        var lines = await ReadAsync(await _service.GetSetsCsvLinesAsync(userId, null, CancellationToken.None));

        // Assert
        Assert.Equal(2, lines.Count);
        Assert.Equal($"2026-03-01 07:30:00,Push,{expectedField},1,8,60.5,2,62.5,8,AddRep,{sessionId},false", lines[1]);
    }

    [Fact]
    public async Task GetSetsCsvLinesAsync_LeavesOptionalColumnsEmpty_AndKeepsAMissingWorkoutNameEmpty()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        var sessionId = Guid.CreateVersion7();
        _usersRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        StubRows(userId, new ExportSetRowDto(sessionId, new DateTimeOffset(2026, 3, 1, 9, 30, 0, TimeSpan.Zero), null, "Squat", 3, 5, 100m, null, null, null, null));

        // Act
        var lines = await ReadAsync(await _service.GetSetsCsvLinesAsync(userId, null, CancellationToken.None));

        // Assert
        Assert.Equal($"2026-03-01 09:30:00,,Squat,3,5,100,,,,,{sessionId},false", lines[1]);
    }

    [Fact]
    public async Task GetSetsCsvLinesAsync_ThrowsUserNotFound_BeforeReadingAnyRow()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        _usersRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>()).Returns((User?)null);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.GetSetsCsvLinesAsync(userId, null, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.UserNotFound, exception.Code);
        await _exportRepository.DidNotReceive().GetSetRowsAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetSetsCsvLinesAsync_ReadsEveryPageOnceWithoutGapsOrDoubles()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        _usersRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        var all = Enumerable.Range(1, 103)
            .Select(number => new ExportSetRowDto(Guid.CreateVersion7(), new DateTimeOffset(2026, 3, 1, 9, 30, 0, TimeSpan.Zero), "Push", $"Row {number}", 1, 8, 60m, null, null, null, null))
            .ToList();
        _exportRepository.GetSetRowsAsync(userId, 0, 100, Arg.Any<CancellationToken>()).Returns(all.Take(100).ToList());
        _exportRepository.GetSetRowsAsync(userId, 100, 100, Arg.Any<CancellationToken>()).Returns(all.Skip(100).ToList());
        _exportRepository.GetSetRowsAsync(userId, 200, 100, Arg.Any<CancellationToken>()).Returns(new List<ExportSetRowDto>());

        // Act
        var lines = await ReadAsync(await _service.GetSetsCsvLinesAsync(userId, null, CancellationToken.None));

        // Assert
        Assert.Equal(104, lines.Count);
        Assert.Equal(all.Select(row => row.ExerciseName), lines.Skip(1).Select(line => line.Split(',')[2]));
    }

    [Theory]
    [InlineData("Europe/Bucharest", "Date,", "2027-01-16 00:30:00")]
    [InlineData(null, "Date (UTC),", "2027-01-15 22:30:00")]
    public async Task GetSetsCsvLinesAsync_ShowsTheRequestedTimeZoneAndNamesItInTheHeading(string? timeZone, string headerStart, string expectedDate)
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        _usersRepository.GetByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        StubRows(userId, new ExportSetRowDto(Guid.CreateVersion7(), new DateTimeOffset(2027, 1, 15, 22, 30, 0, TimeSpan.Zero), "Push", "Squat", 1, 5, 100m, null, null, null, null));

        // Act
        var lines = await ReadAsync(await _service.GetSetsCsvLinesAsync(userId, timeZone, CancellationToken.None));

        // Assert
        Assert.StartsWith(headerStart, lines[0]);
        Assert.StartsWith(expectedDate, lines[1]);
    }

    private void StubRows(Guid userId, params ExportSetRowDto[] rows)
    {
        _exportRepository.GetSetRowsAsync(userId, 0, 100, Arg.Any<CancellationToken>()).Returns(rows.ToList());
        _exportRepository.GetSetRowsAsync(userId, 100, 100, Arg.Any<CancellationToken>()).Returns(new List<ExportSetRowDto>());
    }

    private static async Task<List<string>> ReadAsync(IAsyncEnumerable<string> lines)
    {
        var result = new List<string>();

        await foreach (var line in lines)
        {
            result.Add(line);
        }

        return result;
    }
}
