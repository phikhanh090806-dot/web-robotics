namespace web_robotics.Services;

public sealed class ReviewListUpdates
{
    private TaskCompletionSource projects = NewSignal();
    private TaskCompletionSource articles = NewSignal();

    public Task WatchProjects() => Volatile.Read(ref projects).Task;
    public Task WatchArticles() => Volatile.Read(ref articles).Task;

    public void ProjectsChanged() => Interlocked.Exchange(ref projects, NewSignal()).SetResult();
    public void ArticlesChanged() => Interlocked.Exchange(ref articles, NewSignal()).SetResult();

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
