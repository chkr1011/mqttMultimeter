using System.Collections.ObjectModel;

namespace mqttMultimeter.Extensions;

public static class ObservableCollectionSyncExtensions
{
    /// <summary>
    /// Synchronizes <paramref name="target"/> to match <paramref name="desired"/> in place
    /// using minimal add, move, and remove operations so active DataGrid/ListBox selection is preserved.
    /// </summary>
    public static void SyncOrderInPlace<T>(this ObservableCollection<T> target, IReadOnlyList<T> desired)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(desired);

        if (desired.Count == 0)
        {
            if (target.Count > 0)
            {
                target.Clear();
            }

            return;
        }

        var desiredSet = new HashSet<T>(desired, ReferenceEqualityComparer.Instance);
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!desiredSet.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (var targetIndex = 0; targetIndex < desired.Count; targetIndex++)
        {
            var item = desired[targetIndex];
            if (targetIndex < target.Count && ReferenceEquals(target[targetIndex], item))
            {
                continue;
            }

            var existingIndex = -1;
            for (var j = targetIndex + 1; j < target.Count; j++)
            {
                if (ReferenceEquals(target[j], item))
                {
                    existingIndex = j;
                    break;
                }
            }

            if (existingIndex >= 0)
            {
                target.Move(existingIndex, targetIndex);
            }
            else
            {
                target.Insert(targetIndex, item);
            }
        }
    }
}
