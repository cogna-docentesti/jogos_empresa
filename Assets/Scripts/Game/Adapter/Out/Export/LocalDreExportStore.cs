// Game/Adapter/Out/Export/LocalDreExportStore.cs
// Onde o arquivo exportado fica:
//   Windows (jogo e Editor): Documentos\Jogo de Empresas\Exportações
//   Android e demais:        pasta de dados do app (Application.persistentDataPath)/Exportacoes
using System;
using System.IO;
using System.Text;
using Game.Application.Ports.Out;
using UnityEngine;

namespace Game.Adapter.Out.Export
{
    public sealed class LocalDreExportStore : IDreExportStore
    {
        public static string Folder
        {
            get
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (!string.IsNullOrEmpty(documents)) return Path.Combine(documents, "Jogo de Empresas", "Exportações");
#endif
                return Path.Combine(UnityEngine.Application.persistentDataPath, "Exportacoes");
            }
        }

        public string Save(string fileName, string content)
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, fileName);
            File.WriteAllText(path, content, new UTF8Encoding(true));    // BOM: o Excel reconhece os acentos
            return path;
        }
    }
}
