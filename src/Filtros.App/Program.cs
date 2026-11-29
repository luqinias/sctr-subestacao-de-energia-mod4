namespace Filtros.App;

internal static class Program
{
    /// <summary>Ponto de entrada do Módulo 4.</summary>
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var janela = new Form
        {
            Text = "Módulo 4 – Filtragem de parâmetros e eventos em tempo real",
            Width = 1280,
            Height = 800,
            StartPosition = FormStartPosition.CenterScreen,
        };
        Application.Run(janela);
    }
}
