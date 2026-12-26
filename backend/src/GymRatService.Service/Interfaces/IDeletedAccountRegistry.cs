namespace GymRatService.Service.Interfaces;

public interface IDeletedAccountRegistry
{
    void Add(Guid userId);

    bool Contains(Guid userId);
}
