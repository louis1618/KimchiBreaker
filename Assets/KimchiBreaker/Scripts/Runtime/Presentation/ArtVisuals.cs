using UnityEngine;

namespace KimchiBreaker.Presentation
{
    /// <summary>
    /// 아트 모델을 "겉모습만" 띄우는 도우미.
    /// 원본의 메시/머티리얼/계층 구조만 복사하고 스크립트, 충돌체, 물리는 가져오지 않는다
    /// (네트워크 게임에서는 판정과 물리를 서버 쪽 오브젝트가 맡고, 다른 씬용 스크립트가 끼어들면 안 되기 때문).
    /// </summary>
    public static class ArtVisuals
    {
        const int k_MaxDepth = 16;

        /// <summary>
        /// <paramref name="source"/> 의 겉모습을 복사해 <paramref name="parent"/> 아래에 붙인다.
        /// 반환값은 복사본을 감싸는 빈 오브젝트(회전 없음)로, 크기 맞추기는 이 오브젝트에 한다.
        /// </summary>
        /// <param name="materialOverride">개수가 같을 때만 렌더러의 머티리얼을 이것으로 바꾼다.</param>
        public static GameObject CloneVisual(GameObject source, Transform parent, string name, Material[] materialOverride = null)
        {
            if (source == null)
            {
                return null;
            }

            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            CopyNode(source.transform, holder.transform, materialOverride, 0);
            if (holder.GetComponentInChildren<Renderer>(true) == null)
            {
                Object.Destroy(holder);
                return null;
            }

            return holder;
        }

        static void CopyNode(Transform source, Transform parent, Material[] materialOverride, int depth)
        {
            if (depth > k_MaxDepth)
            {
                return;
            }

            var node = new GameObject(source.name);
            Transform t = node.transform;
            t.SetParent(parent, false);
            t.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            t.localScale = source.localScale;

            if (source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null && source.TryGetComponent(out MeshRenderer meshRenderer))
            {
                node.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var copy = node.AddComponent<MeshRenderer>();
                copy.sharedMaterials = PickMaterials(meshRenderer.sharedMaterials, materialOverride);
                copy.shadowCastingMode = meshRenderer.shadowCastingMode;
                copy.receiveShadows = meshRenderer.receiveShadows;
            }
            else if (source.TryGetComponent(out SkinnedMeshRenderer skinned) && skinned.sharedMesh != null)
            {
                node.AddComponent<MeshFilter>().sharedMesh = skinned.sharedMesh;
                var copy = node.AddComponent<MeshRenderer>();
                copy.sharedMaterials = PickMaterials(skinned.sharedMaterials, materialOverride);
            }

            node.SetActive(source.gameObject.activeSelf);
            for (int i = 0; i < source.childCount; i++)
            {
                CopyNode(source.GetChild(i), t, materialOverride, depth + 1);
            }
        }

        static Material[] PickMaterials(Material[] original, Material[] materialOverride)
        {
            if (materialOverride == null || original == null || materialOverride.Length != original.Length)
            {
                return original;
            }

            for (int i = 0; i < materialOverride.Length; i++)
            {
                if (materialOverride[i] == null)
                {
                    return original;
                }
            }

            return materialOverride;
        }

        /// <summary>
        /// <paramref name="root"/> 아래 메시 전체를 감싸는 상자를 <paramref name="space"/> 의 로컬 좌표로 구한다.
        /// 오브젝트가 월드에서 어떻게 돌아가 있든 같은 결과가 나온다.
        /// </summary>
        public static bool TryGetLocalBounds(Transform space, GameObject root, out Bounds bounds)
        {
            bounds = default;
            if (space == null || root == null)
            {
                return false;
            }

            bool any = false;
            Matrix4x4 toSpace = space.worldToLocalMatrix;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                Matrix4x4 matrix = toSpace * filter.transform.localToWorldMatrix;
                Bounds local = mesh.bounds;
                Vector3 min = local.min;
                Vector3 max = local.max;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3(
                        (corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y,
                        (corner & 4) == 0 ? min.z : max.z);
                    point = matrix.MultiplyPoint3x4(point);
                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            return any;
        }

        /// <summary>
        /// 감싸는 오브젝트(<see cref="CloneVisual"/> 의 반환값)를 균일하게 키우거나 줄여 가장 긴 변이 <paramref name="size"/> 가 되게 하고,
        /// 중심(또는 바닥 가운데)이 부모의 원점에 오게 옮긴다.
        /// </summary>
        public static void FitUniform(GameObject holder, float size, bool bottomAtOrigin)
        {
            Transform parent = holder != null ? holder.transform.parent : null;
            if (parent == null || !TryGetLocalBounds(parent, holder, out Bounds bounds))
            {
                return;
            }

            float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (longest < 0.0001f || size <= 0f)
            {
                return;
            }

            holder.transform.localScale *= size / longest;
            Recenter(holder, bottomAtOrigin);
        }

        /// <summary>
        /// 축마다 따로 늘려 상자 크기를 <paramref name="size"/> 로 맞춘다(감싸는 오브젝트가 부모와 같은 방향일 때만 정확).
        /// </summary>
        public static void FitBox(GameObject holder, Vector3 size, bool bottomAtOrigin)
        {
            Transform parent = holder != null ? holder.transform.parent : null;
            if (parent == null || !TryGetLocalBounds(parent, holder, out Bounds bounds))
            {
                return;
            }

            Vector3 current = bounds.size;
            if (current.x < 0.0001f || current.y < 0.0001f || current.z < 0.0001f)
            {
                return;
            }

            Vector3 scale = holder.transform.localScale;
            holder.transform.localScale = new Vector3(scale.x * size.x / current.x, scale.y * size.y / current.y, scale.z * size.z / current.z);
            Recenter(holder, bottomAtOrigin);
        }

        /// <summary>가장 긴 수평 축이 부모의 Z 축을 향하도록 감싸는 오브젝트를 돌린다(세워진 경우 눕힌다).</summary>
        public static void AlignLongestAxisToZ(GameObject holder)
        {
            Transform parent = holder != null ? holder.transform.parent : null;
            if (parent == null || !TryGetLocalBounds(parent, holder, out Bounds bounds))
            {
                return;
            }

            Vector3 size = bounds.size;
            if (size.y > size.x && size.y > size.z)
            {
                holder.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * holder.transform.localRotation;
                TryGetLocalBounds(parent, holder, out bounds);
                size = bounds.size;
            }

            if (size.x > size.z)
            {
                holder.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * holder.transform.localRotation;
            }
        }

        static void Recenter(GameObject holder, bool bottomAtOrigin)
        {
            Transform t = holder.transform;
            if (!TryGetLocalBounds(t.parent, holder, out Bounds bounds))
            {
                return;
            }

            Vector3 anchor = bottomAtOrigin ? new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) : bounds.center;
            t.localPosition -= anchor;
        }

        public static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null)
            {
                return;
            }

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
            }
        }

        public static void SetRenderersEnabled(GameObject root, bool enabled)
        {
            if (root == null)
            {
                return;
            }

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = enabled;
            }
        }

        public static void SetShadows(GameObject root, bool cast)
        {
            if (root == null)
            {
                return;
            }

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = cast ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }
}
