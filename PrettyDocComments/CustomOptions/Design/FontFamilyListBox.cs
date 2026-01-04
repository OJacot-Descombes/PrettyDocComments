using System.Drawing;
using System.Windows.Forms;

namespace PrettyDocComments.CustomOptions.Design;

internal class FontFamilyListBox : ListBox
{
    private const string ExampleText = "Abc 123";

    private readonly int _minItemHeight;

    public FontFamilyListBox()
    {
        IntegralHeight = false;
        SelectionMode = SelectionMode.One;
        _minItemHeight = Math.Max(ItemHeight, 18);
        Height = 16 * ItemHeight + 3;
        DrawMode = DrawMode.OwnerDrawVariable;
    }

    public void Fill(string selectedValue)
    {
        foreach (var family in FontFamily.Families) {
            int index = Items.Add(family.Name);
            if (family.Name == selectedValue) {
                SelectedIndex = index;
            }
        }
    }

    protected override void OnMeasureItem(MeasureItemEventArgs e)
    {
        string fontFamilyName = (string)Items[e.Index];
        using var exampleFont = new Font(fontFamilyName, 12);
        float exampleHeight = e.Graphics.MeasureString(ExampleText, exampleFont).Height;
        e.ItemHeight = Math.Max(_minItemHeight, (int)exampleHeight);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        string fontFamilyName = (string)Items[e.Index];
        using var exampleFont = new Font(fontFamilyName, 12);
        using var brush = new SolidBrush(e.ForeColor);
        e.DrawBackground();
        e.Graphics.DrawString(exampleFont.Name, Font, brush, e.Bounds.X, e.Bounds.Y);

        float textWidth = e.Graphics.MeasureString(exampleFont.Name, Font).Width;
        float exampleWidth = e.Graphics.MeasureString(ExampleText, exampleFont).Width;
        if (textWidth + exampleWidth + 3 < e.Bounds.Width) {
            e.Graphics.DrawString(ExampleText, exampleFont, brush, e.Bounds.Right - exampleWidth - 1, e.Bounds.Y);
        }
        e.DrawFocusRectangle();
    }
}
