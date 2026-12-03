// Game/Application/Ports/Out/IDreExport.cs
// Portas de saída do export da DRE. O caso de uso monta o demonstrativo; quem decide o formato
// do arquivo (CSV hoje) e onde ele é gravado são os adaptadores.
using Game.Application.UseCases.Simulation;

namespace Game.Application.Ports.Out
{
    /// Converte o demonstrativo em texto de um formato de arquivo (ex.: CSV para Excel).
    public interface IDreDocumentWriter
    {
        string Extension { get; }                       // "csv"
        string Render(DreStatement statement);
    }

    /// Grava o arquivo e devolve o caminho completo.
    public interface IDreExportStore
    {
        string Save(string fileName, string content);
    }
}
