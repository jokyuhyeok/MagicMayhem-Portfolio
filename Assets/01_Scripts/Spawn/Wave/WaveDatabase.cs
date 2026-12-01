using UnityEngine;
using System.Collections.Generic;

namespace Spawn.Wave
{
    [CreateAssetMenu(fileName = "WaveDatabase", menuName = "Wave/Wave Database")]
    public class WaveDatabase : ScriptableObject
    {
        [Header("Data")]
        [SerializeField] private List<WaveStageRow> _stages = new();
        [SerializeField] private List<WaveTemplate> _templates = new();

        public WaveStageRow GetStage(int id)
        {
            return _stages.Find(stage => stage.Id == id);
        }

        public WaveTemplate GetTemplate(int templateId)
        {
            return _templates.Find(template => template.Id == templateId);
        }

        public int PickTemplates(WaveStageRow stage, int lastTemplate)
        {
            List<int> candidates = stage.Pool.FindAll(id => id != lastTemplate);
            return candidates[Random.Range(0, candidates.Count)];
        }

        public void SetData(List<WaveStageRow> stages, List<WaveTemplate> templates)
        {
            _stages = stages;
            _templates = templates;
        }
    }
}