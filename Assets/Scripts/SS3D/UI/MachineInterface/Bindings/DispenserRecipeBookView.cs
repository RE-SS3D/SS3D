using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The chem dispenser's Recipes tab (UI bible "Reagent dispensers"): its two tabs, and the book behind the second. Which tab is
    /// open is the viewer's own; the bar's dispensers have no book and no tabs.
    /// </summary>
    public sealed class DispenserRecipeBookView
    {
        private readonly VisualElement _tabs;
        private readonly VisualElement _taps;
        private readonly VisualElement _book;
        private readonly VisualElement _medicines;
        private readonly VisualElement _steps;
        private readonly VisualElement _tapsTab;
        private readonly VisualElement _bookTab;
        private int _shown = -1;
        private bool _open;

        public DispenserRecipeBookView(VisualElement q)
        {
            _tabs = q.Q<VisualElement>("tabs");
            _taps = q.Q<VisualElement>("taps-page");
            _book = q.Q<VisualElement>("book-page");
            _medicines = q.Q<VisualElement>("book-medicines");
            _steps = q.Q<VisualElement>("book-steps");
            _tapsTab = q.Q<VisualElement>("tab-taps");
            _bookTab = q.Q<VisualElement>("tab-book");
            _tapsTab?.RegisterCallback<ClickEvent>(HandleTaps);
            _bookTab?.RegisterCallback<ClickEvent>(HandleBook);
        }

        public void Bind(DispenserRecipeRow[] medicines, DispenserRecipeRow[] steps)
        {
            VesselPanelView.Show(_tabs, medicines.Length > 0);
            if (_shown != medicines.Length + steps.Length)
            {
                _shown = medicines.Length + steps.Length;
                Fill(_medicines, medicines);
                Fill(_steps, steps);
            }

            Open(_open && medicines.Length > 0);
        }

        public void Disconnect()
        {
            _tapsTab?.UnregisterCallback<ClickEvent>(HandleTaps);
            _bookTab?.UnregisterCallback<ClickEvent>(HandleBook);
        }

        private void HandleTaps(ClickEvent click) => Open(false);

        private void HandleBook(ClickEvent click) => Open(true);

        private void Open(bool book)
        {
            _open = book;
            VesselPanelView.Show(_taps, !book);
            VesselPanelView.Show(_book, book);
            _tapsTab?.EnableInClassList("is-on", !book);
            _bookTab?.EnableInClassList("is-on", book);
        }

        private static void Fill(VisualElement into, IReadOnlyList<DispenserRecipeRow> rows)
        {
            into?.Clear();
            for (int i = 0; into != null && i < rows.Count; i++)
            {
                DispenserRecipeRow recipe = rows[i];
                var row = new VisualElement();
                row.AddToClassList("dispenser-recipe");
                var head = new VisualElement();
                head.AddToClassList("dispenser-recipe__head");
                head.Add(VesselPanelView.Text(recipe.Name, "dispenser-recipe__name"));
                head.Add(VesselPanelView.Text(recipe.Does, "dispenser-recipe__does"));
                if (!string.IsNullOrEmpty(recipe.Heat))
                {
                    head.Add(VesselPanelView.Text(recipe.Heat, "dispenser-recipe__heat"));
                }

                row.Add(head);
                row.Add(VesselPanelView.Text(recipe.Parts, "dispenser-recipe__parts"));
                into.Add(row);
            }
        }
    }
}
