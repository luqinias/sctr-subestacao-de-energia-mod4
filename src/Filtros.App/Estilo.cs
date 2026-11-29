using System.Reflection;

namespace Filtros.App;

/// <summary>Cores e fábrica de controles da interface (mesma paleta da Figura 2.4.3.1 do TR).</summary>
internal static class Estilo
{
    public static readonly Color Verde = Color.FromArgb(46, 125, 50);
    public static readonly Color Ambar = Color.FromArgb(184, 134, 11);
    public static readonly Color Vermelho = Color.FromArgb(198, 40, 40);
    public static readonly Color Cinza = Color.FromArgb(97, 97, 97);
    public static readonly Color FundoTitulo = Color.FromArgb(220, 228, 242);
    public static readonly Color FundoOk = Color.FromArgb(241, 248, 233);
    public static readonly Color FundoErro = Color.FromArgb(253, 236, 234);

    public static readonly Font Negrito = new(Control.DefaultFont, FontStyle.Bold);
    public static readonly Font Grande = new(Control.DefaultFont.FontFamily, 11f, FontStyle.Bold);

    /// <summary>Grade somente leitura, uma linha por item, sem cintilar na atualização de 500 ms.</summary>
    public static DataGridView Grade(params (string Titulo, float Peso)[] colunas)
    {
        var grade = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        };
        grade.ColumnHeadersDefaultCellStyle.Font = Negrito;
        grade.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(232, 232, 232);
        grade.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 248, 248);
        foreach (var (titulo, peso) in colunas)
        {
            grade.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = titulo,
                FillWeight = peso,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            });
        }

        // DoubleBuffered é protegido; ligá-lo evita o cintilar a cada atualização.
        typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(grade, true);
        return grade;
    }

    /// <summary>Quadro com título no estilo do protótipo e o número do elemento (❶ a ❽).</summary>
    public static GroupBox Quadro(string titulo, Control conteudo)
    {
        var quadro = new GroupBox
        {
            Text = titulo,
            Dock = DockStyle.Fill,
            Font = Negrito,
            Padding = new Padding(8, 6, 8, 8),
        };
        conteudo.Font = Control.DefaultFont;
        quadro.Controls.Add(conteudo);
        return quadro;
    }

    /// <summary>
    /// Mantém as linhas da grade iguais aos itens, atualizando no lugar (a seleção e a rolagem não se perdem).
    /// A chave de cada linha fica em <see cref="DataGridViewRow.Tag"/>.
    /// </summary>
    public static void Sincroniza<T>(DataGridView grade, IReadOnlyList<T> itens, Func<T, object> chave, Func<T, object[]> valores, Action<DataGridViewRow, T>? estilo = null)
    {
        var porChave = grade.Rows.Cast<DataGridViewRow>().Where(r => r.Tag is not null).ToDictionary(r => r.Tag!);
        var vistas = new HashSet<object>();
        for (var i = 0; i < itens.Count; i++)
        {
            var item = itens[i];
            var k = chave(item);
            vistas.Add(k);
            if (!porChave.TryGetValue(k, out var linha))
            {
                var indice = grade.Rows.Add();
                linha = grade.Rows[indice];
                linha.Tag = k;
            }

            var v = valores(item);
            for (var c = 0; c < v.Length && c < linha.Cells.Count; c++)
            {
                if (!Equals(linha.Cells[c].Value, v[c]))
                {
                    linha.Cells[c].Value = v[c];
                }
            }

            estilo?.Invoke(linha, item);
        }

        foreach (var linha in porChave.Values.Where(r => !vistas.Contains(r.Tag!)).ToArray())
        {
            grade.Rows.Remove(linha);
        }
    }
}
