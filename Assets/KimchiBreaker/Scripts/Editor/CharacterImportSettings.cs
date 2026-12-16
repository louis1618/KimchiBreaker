using System;
using UnityEditor;
using UnityEngine;

namespace KimchiBreaker.EditorTools
{
    /// <summary>
    /// Resources/KimchiBreaker/Characters 의 캐릭터 FBX/텍스처를 가져올 때 설정을 자동으로 맞춘다.
    /// - 모델: Generic 뼈대, 축 변환 굽기, 카메라/조명 제외, 재질은 URP 재질로 변환
    /// - 동작: Idle/Walk/Mix/Cheer/HeadWhip 은 반복
    /// - 얼굴 텍스처: 픽셀이 번지지 않도록 Point 필터, 밉맵 없음
    /// 설정을 바꾸면 <see cref="k_Version"/> 을 올려 모든 캐릭터를 다시 가져오게 한다.
    /// </summary>
    public sealed class CharacterImportSettings : AssetPostprocessor
    {
        const uint k_Version = 1;
        const string k_Folder = "Assets/KimchiBreaker/Resources/KimchiBreaker/Characters/";

        static readonly string[] s_LoopingClips = { "Idle", "Walk", "Mix", "Cheer", "HeadWhip" };

        public override uint GetVersion() => k_Version;

        bool IsCharacterAsset => assetPath.StartsWith(k_Folder, StringComparison.Ordinal);

        void OnPreprocessModel()
        {
            if (!IsCharacterAsset)
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false; // 목/머리 뼈를 코드에서 찾아 돌린다
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.materialSearch = ModelImporterMaterialSearch.Local;
            importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
        }

        void OnPreprocessAnimation()
        {
            if (!IsCharacterAsset)
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                string name = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
                clip.loopTime = Array.IndexOf(s_LoopingClips, name) >= 0;
                clip.lockRootRotation = false;
                clip.lockRootHeightY = false;
                clip.lockRootPositionXZ = false;
            }

            importer.clipAnimations = clips;
        }

        void OnPreprocessTexture()
        {
            if (!IsCharacterAsset)
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            if (assetPath.EndsWith("_face.png", StringComparison.Ordinal))
            {
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Repeat;
            }
        }
    }
}
