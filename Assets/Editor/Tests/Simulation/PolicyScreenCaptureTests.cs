// Assets/Editor/Tests/Simulation/PolicyScreenCaptureTests.cs
// Monta a tela "Políticas do mês" de verdade (MonthlyCalendarView) numa cena de prévia,
// confere que nenhum texto fica cortado e salva uma imagem em output/politicas-do-mes/politicas-do-mes.png.
using System.Collections.Generic;
using System.Reflection;
using Game.Adapter.In.UI;
using Game.Application.UseCases.Simulation;
using Game.Domain.Simulation;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class PolicyScreenCaptureTests
{
    [Test]
    public void Textos_das_politicas_estao_no_SimulationConfig()
    {
        var config = Resources.Load<SimulationConfigAsset>("Simulation/SimulationConfig");
        foreach (var o in config.policies.FindAll(p => p.policyId == "marketing" || p.policyId == "loyalty"))
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(o.summary), o.optionId);
            Assert.Greater(o.implications.Count, 0, o.optionId);
        }
    }

    [Test]
    public void Tela_mostra_so_marketing_e_fidelizacao_sem_texto_cortado()
    {
        var root = new GameObject("Policies capture", typeof(RectTransform), typeof(Canvas));
        var scene = EditorSceneManager.NewPreviewScene();
        SceneManager.MoveGameObjectToScene(root, scene);
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        ((RectTransform)root.transform).sizeDelta = new Vector2(1920, 1080);
        try
        {
            var viewObject = new GameObject("MonthlyCalendar", typeof(RectTransform));
            viewObject.transform.SetParent(root.transform, false);
            var rect = (RectTransform)viewObject.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            var view = viewObject.AddComponent<MonthlyCalendarView>();
            view.Bind(() => { }, () => { });

            var cat = SampleCatalog.Build();
            var config = Resources.Load<SimulationConfigAsset>("Simulation/SimulationConfig");
            foreach (var list in cat.Policies.Values)
                foreach (var o in list)
                {
                    var saved = config.policies.Find(p => p.policyId == o.PolicyId && p.optionId == o.OptionId);
                    if (saved == null) continue;
                    o.Summary = saved.summary;
                    o.Implications = new List<string>(saved.implications);
                }
            var data = new PlanningData
            {
                Month = 1, MonthsPerMatch = 3, Options = cat.Policies, Constants = cat.Constants,
                Current = new MonthPolicies { Marketing = "medium", Loyalty = "program", Supplier = "premium" }
            };
            view.ConfigurePolicies(data);
            Assert.AreEqual("standard", view.ChosenPolicies.Supplier, "política oculta volta ao padrão");

            typeof(MonthlyCalendarView).GetMethod("ShowPolicies", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(view, new object[] { data });
            var modal = viewObject.transform.Find("CalendarDecisionModal");
            modal.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
            var panel = modal.Find("Surface/MonthlyPolicies");
            Assert.IsNotNull(panel);
            Assert.IsNull(panel.Find("Caption_supplier"));
            Assert.IsNull(panel.Find("Caption_training"));
            Assert.IsNotNull(panel.Find("marketing_high"));
            Assert.IsNotNull(panel.Find("loyalty_program"));

            panel.Find("marketing_low").GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual("low", view.ChosenPolicies.Marketing);
            StringAssert.Contains("Marketing baixo", panel.Find("Implications/Title_marketing").GetComponent<TMP_Text>().text);
            StringAssert.Contains("2.400", panel.Find("Total").GetComponent<TMP_Text>().text);   // 1.500 + 900

            Canvas.ForceUpdateCanvases();
            foreach (var text in panel.GetComponentsInChildren<TMP_Text>())
            {
                text.ForceMeshUpdate();
                Assert.IsFalse(text.isTextOverflowing, $"{text.transform.parent.name}/{text.name}: {text.text}");
            }
            Capture(root, scene, 1920, 1080, "output/politicas-do-mes/politicas-do-mes.png");
        }
        finally { Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene); }
    }

    private static void Capture(GameObject root, Scene scene, int width, int height, string path)
    {
        var cameraObject = new GameObject("Preview camera", typeof(Camera));
        SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.GetComponent<Camera>();
        camera.enabled = false; camera.orthographic = true; camera.orthographicSize = height * .5f;
        camera.transform.position = new Vector3(0, 0, -10); camera.nearClipPlane = .1f; camera.farClipPlane = 100;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Game.Adapter.In.UI.Theme.GamePalette.Plum;
        camera.aspect = (float)width / height; camera.scene = scene;
        foreach (var canvas in root.GetComponentsInChildren<Canvas>(true)) canvas.worldCamera = camera;
        var target = new RenderTexture(width, height, 24);
        var previous = RenderTexture.active;
        var image = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            target.Create(); Canvas.ForceUpdateCanvases();
            RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            Object.DestroyImmediate(image); Object.DestroyImmediate(target); Object.DestroyImmediate(cameraObject);
        }
    }
}
