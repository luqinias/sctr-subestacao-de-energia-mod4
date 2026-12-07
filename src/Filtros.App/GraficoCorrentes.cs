using System.Drawing.Drawing2D;
using System.Globalization;
using Filtros.Net.Monitoramento;

namespace Filtros.App;

/// <summary>
/// Gráfico das correntes de uma MU nos últimos 10 s (aba do Módulo 1), desenhado com GDI+ e buffer duplo, sem
/// biblioteca externa. As linhas tracejadas são os limites das regras cadastradas sobre ia, ib ou ic.
/// </summary>
internal sealed class GraficoCorrentes : Control
{
    private static readonly Color[] CoresFases = [Color.FromArgb(198, 40, 40), Color.FromArgb(46, 125, 50), Color.FromArgb(21, 101, 192)];
    private IReadOnlyList<PontoCorrente> _pontos = [];
    private IReadOnlyList<(double Valor, string Rotulo)> _limites = [];
    private string _titulo = "Selecione uma MU na tabela";

    public GraficoCorrentes()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
    }

    public void Atualiza(string titulo, IReadOnlyList<PontoCorrente> pontos, IReadOnlyList<(double Valor, string Rotulo)> limites)
    {
        _titulo = titulo;
        _pontos = pontos;
        _limites = limites;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var area = new Rectangle(56, 26, Math.Max(10, Width - 72), Math.Max(10, Height - 52));
        using var fonte = new Font(Font.FontFamily, 8.5f);
        TextRenderer.DrawText(g, _titulo, Estilo.Negrito, new Point(area.Left, 4), Color.Black);

        // Escala vertical pelas correntes; um limite entra na escala só se estiver perto delas (até 60% acima do
        // pico). Os de fora são listados no topo, para a escala não esmagar a curva.
        var correntes = _pontos.SelectMany(p => new[] { p.Ia, p.Ib, p.Ic }).ToArray();
        var pico = correntes.Length == 0 ? 0 : correntes.Max();
        var visiveis = _limites.Where(l => correntes.Length == 0 || l.Valor <= Math.Max(pico * 1.6, 1)).ToArray();
        var fora = _limites.Except(visiveis).ToArray();
        var valores = correntes.Concat(visiveis.Select(l => l.Valor)).ToArray();
        // Enquadra a faixa dos dados com folga (sem partir de 0 A, que achataria a oscilação).
        var faixa = valores.Length == 0 ? 1 : Math.Max(1, valores.Max() - valores.Min());
        var maximo = valores.Length == 0 ? 1 : valores.Max() + faixa * 0.4;
        var minimo = valores.Length == 0 ? 0 : Math.Max(0, valores.Min() - faixa * 0.4);
        if (fora.Length > 0)
        {
            TextRenderer.DrawText(g, "acima da escala: " + string.Join(" · ", fora.Select(l => l.Rotulo)), fonte,
                new Point(area.Left + 120, 6), Estilo.Ambar);
        }
        float X(double s) => area.Left + (float)((s + MonitorModulos.JanelaGraficoSegundos) / MonitorModulos.JanelaGraficoSegundos * area.Width);
        float Y(double v) => area.Bottom - (float)((v - minimo) / (maximo - minimo) * area.Height);

        using var grade = new Pen(Color.FromArgb(230, 230, 230));
        for (var i = 0; i <= 4; i++)
        {
            var v = minimo + (maximo - minimo) * i / 4;
            g.DrawLine(grade, area.Left, Y(v), area.Right, Y(v));
            TextRenderer.DrawText(g, v.ToString("0.#", CultureInfo.CurrentCulture) + " A", fonte,
                new Rectangle(0, (int)Y(v) - 8, area.Left - 4, 16), Estilo.Cinza, TextFormatFlags.Right);
        }

        for (var s = -10; s <= 0; s += 2)
        {
            g.DrawLine(grade, X(s), area.Top, X(s), area.Bottom);
            TextRenderer.DrawText(g, s == 0 ? "agora" : $"{s} s", fonte, new Point((int)X(s) - 14, area.Bottom + 4), Estilo.Cinza);
        }

        g.DrawRectangle(Pens.Gray, area);

        for (var i = 0; i < visiveis.Length; i++)
        {
            var (valor, rotulo) = visiveis[i];
            using var caneta = new Pen(Estilo.Ambar, 1.5f) { DashStyle = DashStyle.Dash };
            g.DrawLine(caneta, area.Left, Y(valor), area.Right, Y(valor));
            // Rótulos em posições diferentes, para limites próximos não se sobreporem.
            TextRenderer.DrawText(g, rotulo, fonte, new Point(area.Left + 4 + i % 3 * 260, (int)Y(valor) - 15), Estilo.Ambar);
        }

        string[] nomes = ["ia", "ib", "ic"];
        for (var fase = 0; fase < 3; fase++)
        {
            var linha = _pontos.Select(p => new PointF(X(p.Segundos), Y(fase switch { 0 => p.Ia, 1 => p.Ib, _ => p.Ic }))).ToArray();
            using var caneta = new Pen(CoresFases[fase], 1.6f);
            if (linha.Length > 1)
            {
                g.DrawLines(caneta, linha);
            }

            TextRenderer.DrawText(g, nomes[fase], Estilo.Negrito, new Point(area.Right - 90 + fase * 30, 4), CoresFases[fase]);
        }

        if (_pontos.Count == 0)
        {
            TextRenderer.DrawText(g, "sem medições desta MU nos últimos 10 s", Font, area, Estilo.Cinza,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
