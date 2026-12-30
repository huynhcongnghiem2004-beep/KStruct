using System;
using Autodesk.Revit.UI;

namespace KL.SlabRebar.Revit2024.Commands
{
    public sealed class ExternalEventRunner : IExternalEventHandler
    {
        private Action<UIApplication> _pending;
        private readonly ExternalEvent _event;

        public ExternalEventRunner()
        {
            _event = ExternalEvent.Create(this);
        }

        public void Run(Action<UIApplication> action)
        {
            _pending = action;
            _event.Raise();
        }

        public void Execute(UIApplication app)
        {
            var action = _pending;
            _pending = null;
            action?.Invoke(app);
        }

        public string GetName() => "KL.SlabRebar.ExternalEventRunner";
    }
}
