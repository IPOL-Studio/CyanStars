#nullable enable

using CyanStars.Chart;
using CyanStars.Gameplay.ChartEditor.Command;
using CyanStars.Gameplay.ChartEditor.Management;
using UnityEngine;

namespace CyanStars.Gameplay.ChartEditor
{
    public class ChartEditorSceneRoot : MonoBehaviour
    {
        [SerializeField]
        private MvvmBindManager mvvmBindManager = null!;

        [SerializeField]
        private CommandStack commandStack = null!;

        [SerializeField]
        private ChartEditorMusicManager musicManager = null!;

        [SerializeField]
        private ChartEditorNoteAudioManager noteAudioManager = null!;

        [SerializeField]
        private ShortcutManager shortcutManager = null!;

        [SerializeField]
        private ChartEditorPlayerPrefsManager playerPrefsManager = null!;


        public static MvvmBindManager MvvmBindManager = null!;
        public static CommandStack CommandStack = null!;
        public static ChartEditorMusicManager MusicManager = null!;
        public static ChartEditorNoteAudioManager NoteAudioManager = null!;


        private void Awake()
        {
            MvvmBindManager = mvvmBindManager;
            CommandStack = commandStack;
            MusicManager = musicManager;
            NoteAudioManager = noteAudioManager;
        }


        /// <summary>
        /// 用进入制谱器前准备好的谱包和谱面初始化场景
        /// </summary>
        /// <param name="chartPack">要编辑的谱包</param>
        /// <param name="chartMetadataIndex">要编辑的谱面在谱包元数据中的下标</param>
        /// <param name="chartData">要编辑的谱面数据</param>
        public void InitSceneRoot(
            RuntimeChartPack chartPack,
            int chartMetadataIndex,
            ChartData chartData
        )
        {
            mvvmBindManager.StartBind(
                chartPack.WorkspacePath,
                chartMetadataIndex,
                chartPack.ChartPackData,
                chartData,
                musicManager,
                noteAudioManager,
                shortcutManager,
                playerPrefsManager
            );
        }
    }
}
