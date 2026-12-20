using System.Windows;

namespace DynamicIsland;

internal sealed class ShelfCarryGesture(bool initialPress=false)
{
    bool _pressed;

    internal DragAction Query(DragDropKeyStates keys, bool escape, double distance)
    {
        if (escape || (keys & (DragDropKeyStates.RightMouseButton | DragDropKeyStates.MiddleMouseButton)) != 0)
            return DragAction.Cancel;
        bool left = (keys & DragDropKeyStates.LeftMouseButton) != 0;
        if (initialPress)
        {
            if (!left) initialPress=false;
            return DragAction.Continue;
        }
        if (left && !_pressed && distance < 12) return DragAction.Cancel;
        if (!left && _pressed) return DragAction.Drop;
        _pressed |= left;
        return DragAction.Continue;
    }
}
