using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using DynamicData;
using mqttMultimeter.Extensions;
using mqttMultimeter.Services.Mqtt;
using ReactiveUI;

namespace mqttMultimeter.Common;

public abstract class StreamRecordingPageViewModelBase<TItem> : BasePageViewModel
    where TItem : notnull
{
    protected readonly SourceList<TItem> ItemsSource = new();
    CompositeDisposable _streamCleanup = new();

    public bool IsRecordingEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public virtual void StartStopRecording()
    {
        IsRecordingEnabled = !IsRecordingEnabled;
    }

    public virtual void ClearItems()
    {
        ItemsSource.Clear();
    }

    protected ReadOnlyObservableCollection<TItem> BindStreamItems(
        Func<IObservable<IChangeSet<TItem>>, IObservable<IChangeSet<TItem>>>? configurePipeline,
        params string[] dependentPropertyNames)
    {
        var pipeline = ItemsSource.Connect();
        if (configurePipeline is not null)
        {
            pipeline = configurePipeline(pipeline);
        }

        ReactiveUI.Primitives.LinqExtensions.ObserveOn(pipeline, RxSchedulers.MainThreadScheduler)
            .Bind(out var boundCollection)
            .Subscribe();

        if (dependentPropertyNames.Length > 0)
        {
            ((INotifyCollectionChanged)boundCollection).CollectionChanged += (_, _) =>
            {
                foreach (var propertyName in dependentPropertyNames)
                {
                    this.RaisePropertyChanged(propertyName);
                }
            };
        }

        return boundCollection;
    }

    protected void ConnectBufferedStream<TSource>(
        StreamConnectedEventArgs<TSource> args,
        Func<TSource, bool> predicate,
        Func<TSource, TItem> mapper,
        Action<Exception>? onError = null)
    {
        DisconnectBufferedStream();

        var query = ReactiveUI.Primitives.LinqExtensions.ObserveOn(
            args.Stream
                .Where(predicate)
                .Select(mapper)
                .Buffer(TimeSpan.FromMilliseconds(args.BufferMs))
                .Where(batch => batch.Count > 0),
            RxSchedulers.MainThreadScheduler);

        var subscription = onError is null
            ? query.Subscribe(batch => InsertBatch(batch, args.MaxUiItems))
            : query.Subscribe(batch => InsertBatch(batch, args.MaxUiItems), onError);

        _streamCleanup.Add(subscription);
    }

    protected void DisconnectBufferedStream()
    {
        _streamCleanup.Dispose();
        _streamCleanup = new CompositeDisposable();
    }

    protected virtual void InsertBatch(IList<TItem> batch, int maxUiItems)
    {
        ItemsSource.AddRangeAndTrim(batch, maxUiItems);
    }
}
