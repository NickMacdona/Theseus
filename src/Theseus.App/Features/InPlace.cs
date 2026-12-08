using System.Collections.ObjectModel;

namespace Theseus.App.Features;

internal static class InPlace
{
    /// <summary>
    /// Brings a bound collection into line with what is wanted, touching only what differs. An item
    /// equal to the one already shown keeps the instance on screen, so a refresh that changed
    /// nothing raises no change at all.
    /// </summary>
    public static void Update(ObservableCollection<object> shown, IReadOnlyList<object> wanted)
    {
        for (int index = shown.Count - 1; index >= 0; index--)
        {
            if (!wanted.Contains(shown[index]))
            {
                shown.RemoveAt(index);
            }
        }

        for (int index = 0; index < wanted.Count; index++)
        {
            int current = IndexOf(shown, wanted[index], index);

            if (current == index)
            {
                continue;
            }

            if (current >= 0)
            {
                shown.Move(current, index);
            }
            else
            {
                shown.Insert(index, wanted[index]);
            }
        }

        while (shown.Count > wanted.Count)
        {
            shown.RemoveAt(shown.Count - 1);
        }
    }

    private static int IndexOf(ObservableCollection<object> shown, object item, int from)
    {
        for (int index = from; index < shown.Count; index++)
        {
            if (Equals(shown[index], item))
            {
                return index;
            }
        }

        return -1;
    }
}
