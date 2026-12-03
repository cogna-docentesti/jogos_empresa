// Game/Adapter/In/Controllers/DreExportAction.cs
// Botão "Exportar DRE" das telas de DRE mensal e de comparação do trimestre.
// O botão é uma cópia, feita em tempo de execução, de um botão que já existe no rodapé da tela
// (mesmo estilo e altura); assim a cena não precisa ser editada.
using System;
using Game.Adapter.In.UI;
using Game.Adapter.Out.Export;
using Game.Adapter.Out.Simulation;
using Game.Application.UseCases.Simulation;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Adapter.In.Controllers
{
    public static class DreExportAction
    {
        public const string ButtonName = "ExportDre";

        /// Cria (uma vez) o botão ao lado do modelo. x e largura em pixels do layout 1920x1080.
        public static Button Attach(Button template, float x, float width)
        {
            if (template == null) return null;
            var parent = template.transform.parent;
            var existing = parent.Find(ButtonName);
            if (existing != null) return existing.GetComponent<Button>();

            var copy = UnityEngine.Object.Instantiate(template.gameObject, parent, false);
            copy.name = ButtonName;
            copy.SetActive(true);
            var rect = (RectTransform)copy.transform;
            var source = (RectTransform)template.transform;
            rect.anchoredPosition = new Vector2(x, source.anchoredPosition.y);
            rect.sizeDelta = new Vector2(width, source.sizeDelta.y);
            var button = copy.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();            // a cópia não leva as ações do modelo
            button.interactable = true;
            SharedUiStyles.Bind(button, SharedControlKind.Secondary);
            var label = copy.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = "Exportar DRE";
            button.onClick.AddListener(Run);
            return button;
        }

        public static void Run()
        {
            try
            {
                var session = GameSessionState.Current;
                var db = DatabaseInitializer.DatabaseService?.Connection;
                var config = Resources.Load<SimulationConfigAsset>(UnitySimulationCatalogProvider.ConfigResourcePath);
                if (session == null || db == null || config == null)
                {
                    FeedbackToast.Show("Não há sessão salva para exportar.", FeedbackKind.Warning);
                    return;
                }
                var service = new DreExportService(new SqliteSimulationGateway(db, new UnitySimulationCatalogProvider(config)),
                    new DreCsvWriter(), new LocalDreExportStore());
                var result = service.Export(new DreExportHeader
                {
                    SessionId = session.sessionId, Company = session.companyName, Student = session.studentName,
                    StudentRa = session.studentRA, GeneratedAt = DateTime.Now
                });
                if (!result.Ok) { FeedbackToast.Show(result.Message, FeedbackKind.Warning); return; }
                FeedbackToast.Show(result.Message + " Arquivo salvo em: " + result.Path, FeedbackKind.Success);
#if UNITY_STANDALONE || UNITY_EDITOR
                UnityEngine.Application.OpenURL(new Uri(LocalDreExportStore.Folder).AbsoluteUri);   // abre a pasta no Explorer
#endif
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                FeedbackToast.Show("Não foi possível exportar a DRE. Tente novamente.", FeedbackKind.Error);
            }
        }
    }
}
