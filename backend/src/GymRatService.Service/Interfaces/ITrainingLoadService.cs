using GymRatService.Service.Progression;

namespace GymRatService.Service.Interfaces;

public interface ITrainingLoadService
{
    Task<TrainingLoadState> GetTrainingLoadAsync(Guid userId, CancellationToken cancellationToken);
}
