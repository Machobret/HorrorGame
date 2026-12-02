using System.Collections;
using System.Collections.Generic;
using HorrorEngine;
using HorrorGame.Lighting;
using HorrorGame.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace HorrorGame.Chapter1
{
    [DefaultExecutionOrder(100)]
    internal sealed class FogMovementTutorial : MonoBehaviour
    {
        [SerializeField, Min(.1f)] private float demonstrationSeconds = .75f;
        [SerializeField, Min(.25f)] private float cutEveryMeters = 4.4f;
        [SerializeField, Min(.5f)] private float visibilityRadius = 2.3f;
        [SerializeField, Min(.1f)] private float visibilityFalloff = 1.75f;
        [SerializeField, Min(0f)] private float radiusGrowthPerLesson = .2f;
        [SerializeField, Min(.5f)] private float leverVisibilityRadius = 5.8f;
        [SerializeField, Min(.1f)] private float revealSeconds = 1.8f;
        [SerializeField, Min(0f)] private float fogRevealDelay = .55f;
        [SerializeField, Min(.1f)] private float roadRevealSeconds = 1.35f;

        private enum Phase { Movement, FindLever, PassLever, Inventory, WalkOut, Handoff }
        private const int FogLayer = 13;
        private static readonly int FogCenter = Shader.PropertyToID("_TutorialFogPlayerCenter");
        private static readonly int RoadDashPhase = Shader.PropertyToID("_TutorialRoadDashPhase");
        private static readonly int RoadTextureForward = Shader.PropertyToID("_TutorialRoadTextureForward");
        private static readonly int ParkedStripe = Shader.PropertyToID("_TutorialParkedStripe");
        private static readonly int StripeOpacity = Shader.PropertyToID("_TutorialStripeOpacity");
        private const int TileSize = 16;
        private const float GroundHeight = 2000f;
        internal static readonly Vector3 StagingPosition = new(0f, GroundHeight, 0f);
        internal static bool LoadingNewGame { get; set; }
#if UNITY_EDITOR
        internal const string EditorLaunchKey = "ExaltFall.PlayFogTutorial";

        [UnityEditor.MenuItem("Horror Game/Play Fog Tutorial &#t")]
        private static void PlayFogTutorial()
        {
            if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode ||
                !UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            const string chapterScene = "Assets/Game/Levels/Chapter1/Scenes/1stLevel_Integrated.unity";
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(chapterScene);
            UnityEditor.SessionState.SetBool(EditorLaunchKey, true);
            UnityEditor.EditorApplication.EnterPlaymode();
        }
#endif
        private static readonly Color FogColor = new(.73f, .77f, .76f);
        private static readonly string[] Directions = { "up", "left", "right", "down" };
        private static readonly string[] TankInstructions = { "Walk forward", "Turn left", "Turn right", "Walk backwards" };
        private static readonly string[] AlternateInstructions = { "Move up", "Move left", "Move right", "Move down" };
        private static readonly int[] AlternateOrder = { 0, 1, 3, 2 };

        private readonly List<(GameObject Object, int Layer)> playerLayers = new();
        private readonly Transform[] tiles = new Transform[9];
        private Transform groundSurface;
        private readonly Transform[] groundMist = new Transform[3];
        private Material groundMistMaterial, cameraMistMaterial;
        private ParticleSystem cameraMist;
        private bool awaitingEntryFade;
        private readonly List<Transform> carSources = new();
        private readonly Dictionary<Material, Material> carFogMaterials = new();
        private BoxCollider tutorialCar;
        private bool carEncounterStarted;
        private float distanceUntilCar;
        private readonly Transform[] roadsideLamps = new Transform[5];
        private readonly Vector4[] lampFogCenters = new Vector4[6];
        private Transform leverLamp;
        private static readonly int LampFogCenters = Shader.PropertyToID("_TutorialLampFogCenters");
        private Material roadsideLampMaterial;
        private MaterialPropertyBlock propFogProperties;
        private static readonly int PropFogOpacity = Shader.PropertyToID("_PropFogOpacity");
        private MeshRenderer[] tutorialCarRenderers;
        private float carSpawnTime;
        private static readonly int MistTime = Shader.PropertyToID("_TutorialMistTime");
        private Vector3 lastLampPlayerPosition, lastLampDirection;
        private float nextLampSide = -1f;
        private const float LampSpacing = 6f;
        private readonly List<ButtonControl> bindings = new();
        private PlayerActor player;
        private PlayerSpawnPoint spawn;
        private PlayerMovement movement;
        private PlayerInputListener input;
        private UIInventory inventory;
        private Camera output;
        private CinemachineBrain brain;
        private CinemachineBlendDefinition oldBlend;
        private CinemachineBlenderSettings oldCustomBlends;
        private int oldMask;
        private CameraClearFlags oldClear;
        private Color oldBackground;
        private UniversalAdditionalCameraData cameraData;
        private bool oldPostProcessing;
        private bool cameraOwned;
        private CinemachineCamera shot;
        private float shotYaw;
        private float shotDirection;
        private int cutsUntilWideAngle;
        private Material envelope;
        private Material leverMaterial;
        private Light fill;
        private Image cover;
        private bool walkingIntoFog, playerLockedForReveal;
        private Vector3 departureFogCenter;
        private Phase phase;
        private Vector3 previousPosition;
        private Quaternion previousRotation;
        private float roadDashPhase = 4.2f;
        private Vector3 stripeFacing, stripeAnchor, parkedStripeOrigin;
        private float stripePhaseOffset;
        private float parkedStripePhase, parkedStripeExtent;
        private float stripeOpacity = 1f;
        private bool stripeParked;
        private float travel, progress;
        private int step;
        private bool promptShown, released, acceptedTurn, alternate;
        private Transform lever;
        private Transform leverSupport;
        private Vector3 leverDirection;
        private bool leverApproached, inventoryOpened;
        private float currentRadius, targetRadius;
        private bool leverRevealed;
        private bool leverCloseUp;
        private Mesh leverMesh;
        private InteractionData leverInteractionData;

        internal static void Begin(PlayerActor actor, PlayerSpawnPoint spawnPoint, Mesh leverMesh, bool waitForEntryFade = false)
        {
            if (!actor || !spawnPoint || !CameraSystem.Exists || !CameraSystem.Instance.MainCamera) return;
            var roadMaterial = Resources.Load<Material>("TutorialRoad");
            if (!roadMaterial || !actor.TryGetComponent(out PlayerMovement playerMovement))
            {
                Debug.LogError("Fog tutorial could not initialize its ground shader or player movement.");
                return;
            }

            var root = new GameObject("Chapter 1 Fog Tutorial");
            var tutorial = root.AddComponent<FogMovementTutorial>();
            tutorial.leverMesh = leverMesh;
            tutorial.awaitingEntryFade = waitForEntryFade;
            tutorial.Initialize(actor, playerMovement, spawnPoint, roadMaterial);
        }

        private void Initialize(PlayerActor actor, PlayerMovement playerMovement, PlayerSpawnPoint spawnPoint, Material roadMaterial)
        {
            propFogProperties = new MaterialPropertyBlock();
            player = actor;
            movement = playerMovement;
            spawn = spawnPoint;
            input = player.GetComponentInChildren<PlayerInputListener>(true);
            alternate = IsAlternate();
            currentRadius = targetRadius = visibilityRadius;
            envelope = new Material(roadMaterial);
            envelope.SetColor("_FogColor", FogColor);
            envelope.SetColor("_SurfaceColor", new Color(.36f, .38f, .37f));
            envelope.SetFloat("_GenerateRoad", 1f);
            for (int i = 0; i < tiles.Length; i++)
                tiles[i] = CreateGroundCollider("Reusable ground");
            groundSurface = CreatePrimitive(PrimitiveType.Plane, "Continuous ground surface", envelope, false);
            groundSurface.localScale = new Vector3(2f, 1f, 2f);
            BuildRoadsideLights();
            FindChapterCars();

            output = CameraSystem.Instance.MainCamera;
            brain = output.GetComponent<CinemachineBrain>();
            oldBlend = brain.DefaultBlend;
            oldCustomBlends = brain.CustomBlends;
            brain.CustomBlends = null;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            oldMask = output.cullingMask;
            oldClear = output.clearFlags;
            oldBackground = output.backgroundColor;
            cameraData = output.GetComponent<UniversalAdditionalCameraData>();
            if (cameraData)
            {
                oldPostProcessing = cameraData.renderPostProcessing;
                cameraData.renderPostProcessing = false;
            }
            cameraOwned = true;
            RenderPipelineManager.beginCameraRendering += UpdateFogBeforeRendering;
            AtmosphericFog.PlayerEnvelopeCamera = output;
            output.clearFlags = CameraClearFlags.SolidColor;
            output.backgroundColor = FogColor;
            output.cullingMask = 1 << FogLayer;
            BuildDriftingMist();

            foreach (var renderer in player.GetComponentsInChildren<Renderer>(true))
            {
                var obj = renderer.gameObject;
                if (obj.layer == FogLayer) continue;
                playerLayers.Add((obj, obj.layer));
                obj.layer = FogLayer;
            }
            fill = new GameObject("Fog character fill").AddComponent<Light>();
            fill.transform.SetParent(transform, false);
            fill.type = LightType.Directional;
            fill.cullingMask = 1 << FogLayer;
            fill.intensity = .8f;
            fill.transform.rotation = Quaternion.Euler(48f, -30f, 0f);

            Vector3 start = StagingPosition;
            RecycleGround(start);
            PlacePlayer(start, spawn.transform.rotation);
            StreamRoadsideLight(start, Vector3.ProjectOnPlane(player.transform.forward, Vector3.up));
            stripeAnchor = player.transform.position;
            UpdateEnvelope(start);
            Cut(start);
        }

        private bool IsAlternate() => movement.MovementTypeSetting &&
            movement.MovementTypeSetting.GetAsEnum<PlayerMovementType>() == PlayerMovementType.Alternate;

        private void PlacePlayer(Vector3 position, Quaternion rotation)
        {
            // Actor.PlaceAt owns teleport notifications and camera trigger recovery.
            player.PlaceAt(position, rotation);
            Physics.SyncTransforms();
            previousPosition = player.transform.position;
            previousRotation = player.transform.rotation;
        }

        private Transform CreatePrimitive(PrimitiveType type, string objectName, Material material, bool collides)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = objectName;
            obj.layer = FogLayer;
            obj.transform.SetParent(transform, false);
            obj.GetComponent<Renderer>().sharedMaterial = material;
            if (!collides) obj.GetComponent<Collider>().enabled = false;
            return obj.transform;
        }

        private void RecycleGround(Vector3 position)
        {
            groundSurface.position = new Vector3(position.x, GroundHeight, position.z);
            for (int i = 0; i < groundMist.Length; i++)
                if (groundMist[i])
                    groundMist[i].position = new Vector3(position.x, GroundHeight + .22f + i * .75f, position.z);
            int x = Mathf.FloorToInt(position.x / TileSize);
            int z = Mathf.FloorToInt(position.z / TileSize);
            if (leverSupport && lever.gameObject.activeSelf)
            {
                int leverX = Mathf.FloorToInt(lever.position.x / TileSize);
                int leverZ = Mathf.FloorToInt(lever.position.z / TileSize);
                leverSupport.gameObject.SetActive(Mathf.Abs(x - leverX) > 1 || Mathf.Abs(z - leverZ) > 1);
            }
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int tx = x + dx, tz = z + dz;
                int index = ((tx % 3 + 3) % 3) + 3 * ((tz % 3 + 3) % 3);
                var tile = tiles[index];
                tile.localScale = new Vector3(TileSize, 1f, TileSize);
                tile.position = new Vector3((tx + .5f) * TileSize, GroundHeight - .5f, (tz + .5f) * TileSize);
            }
        }

        private void BuildDriftingMist()
        {
            var shader = Resources.Load<Shader>("TutorialWorldFog");
            if (shader)
            {
                groundMistMaterial = new Material(shader);
                for (int i = 0; i < groundMist.Length; i++)
                {
                    groundMist[i] = CreatePrimitive(PrimitiveType.Plane, "Drifting world fog bank", groundMistMaterial, false);
                    groundMist[i].localScale = new Vector3(5f, 1f, 5f);
                groundMist[i].GetComponent<MeshRenderer>().sortingOrder = i;
                }
            }
            if (awaitingEntryFade)
                MessageBuffer<SceneTransitionEndMessage>.Subscribe(OnMistEntryComplete);
            else
                StartCameraMist();
        }

        private void OnMistEntryComplete(SceneTransitionEndMessage message)
        {
            MessageBuffer<SceneTransitionEndMessage>.Unsubscribe(OnMistEntryComplete);
            awaitingEntryFade = false;
            if (cameraOwned && phase != Phase.Handoff) StartCameraMist();
        }

        private void StartCameraMist()
        {
            var shader = Resources.Load<Shader>("TutorialCameraMist");
            if (!shader || cameraMist) return;
            cameraMistMaterial = new Material(shader);
            var obj = new GameObject("Tutorial camera mist particles");
            obj.SetActive(false);
            obj.layer = FogLayer;
            obj.transform.SetParent(output.transform, false);
            obj.transform.localPosition = new Vector3(0f, 0f, 2.4f);
            cameraMist = obj.AddComponent<ParticleSystem>();
            var main = cameraMist.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startSpeed = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(.12f, .35f);
            main.startColor = new Color(.76f, .8f, .79f, .13f);
            main.maxParticles = 35;
            var emission = cameraMist.emission;
            emission.rateOverTime = 4f;
            var shape = cameraMist.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(4.5f, 2.8f, .2f);
            var velocity = cameraMist.velocityOverLifetime;
            velocity.enabled = true;
            velocity.x = new ParticleSystem.MinMaxCurve(.22f);
            velocity.y = new ParticleSystem.MinMaxCurve(.025f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);
            var fade = cameraMist.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .25f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            obj.GetComponent<ParticleSystemRenderer>().sharedMaterial = cameraMistMaterial;
            obj.SetActive(true);
            cameraMist.Play();
        }


        private void BuildRoadsideLights()
        {
            Transform model = null;
            foreach (var network in FindObjectsByType<HouseToolkit.RoadNetwork>(FindObjectsSortMode.None))
            {
                foreach (var run in network.graph.streetlights)
                {
                    if (!run.prefab) continue;
                    model = run.prefab.transform.Find("streetlight.001");
                    if (model) break;
                }
                if (model) break;
            }
            if (!model || !model.TryGetComponent(out MeshFilter sourceMesh) ||
                !model.TryGetComponent(out MeshRenderer sourceRenderer)) return;

            roadsideLampMaterial = new Material(envelope);
            roadsideLampMaterial.SetFloat("_GenerateRoad", 0f);
            roadsideLampMaterial.SetFloat("_FadePropInFog", 2f);
            roadsideLampMaterial.SetFloat("_GroundZWrite", 0f);
            roadsideLampMaterial.renderQueue = (int)RenderQueue.Transparent;
            roadsideLampMaterial.SetColor("_SurfaceColor", Color.white);
            if (sourceRenderer.sharedMaterial && sourceRenderer.sharedMaterial.mainTexture)
            {
                roadsideLampMaterial.SetTexture("_PropMap", sourceRenderer.sharedMaterial.mainTexture);
                roadsideLampMaterial.SetFloat("_UsePropMap", 1f);
            }

            for (int i = 0; i < roadsideLamps.Length; i++)
            {
                var lamp = new GameObject("Fog roadside streetlight");
                lamp.transform.SetParent(transform, false);
                roadsideLamps[i] = lamp.transform;
                var visual = new GameObject(model.name, typeof(MeshFilter), typeof(MeshRenderer));
                visual.layer = FogLayer;
                visual.transform.SetParent(lamp.transform, false);
                visual.transform.SetLocalPositionAndRotation(model.localPosition, model.localRotation);
                visual.transform.localScale = model.localScale;
                visual.GetComponent<MeshFilter>().sharedMesh = sourceMesh.sharedMesh;
                visual.GetComponent<MeshRenderer>().sharedMaterial = roadsideLampMaterial;
                var collider = visual.AddComponent<MeshCollider>();
                collider.sharedMesh = model.TryGetComponent(out MeshCollider sourceCollider) && sourceCollider.sharedMesh
                    ? sourceCollider.sharedMesh
                    : sourceMesh.sharedMesh;
                lamp.SetActive(false);
            }
        }

        private void StreamRoadsideLight(Vector3 position, Vector3 travelDirection)
        {
            if (!roadsideLampMaterial || travelDirection.sqrMagnitude < .000001f) return;
            Vector3 direction = travelDirection.normalized;
            float distanceSinceLamp = Vector3.ProjectOnPlane(position - lastLampPlayerPosition, Vector3.up).magnitude;
            bool turned = Vector3.Angle(lastLampDirection, direction) > 50f;
            if (lastLampDirection != Vector3.zero && distanceSinceLamp < (turned ? 2f : LampSpacing)) return;

            Vector3 right = Vector3.Cross(Vector3.up, direction);
            Vector3 location = position + direction * (currentRadius + 1.1f) + right * (nextLampSide * 1.65f);
            location.y = GroundHeight;
            Transform available = null;
            float recycleDistance = currentRadius + 2.5f;
            foreach (var lamp in roadsideLamps)
            {
                if (!lamp.gameObject.activeSelf)
                {
                    available = lamp;
                    continue;
                }
                if ((lamp.position - location).sqrMagnitude < 9f) return;
                float distance = Vector3.ProjectOnPlane(lamp.position - position, Vector3.up).magnitude;
                if (distance > recycleDistance && (!available || available.gameObject.activeSelf))
                {
                    available = lamp;
                    recycleDistance = distance;
                }
            }
            if (!available) return;
            Quaternion rotation = Quaternion.LookRotation(direction) *
                Quaternion.Euler(0f, nextLampSide < 0f ? 0f : 180f, 0f);
            available.SetPositionAndRotation(location, rotation);
            available.gameObject.SetActive(true);
            lastLampPlayerPosition = position;
            lastLampDirection = direction;
            nextLampSide = -nextLampSide;
        }

        private void SetPropFogOpacity(Renderer renderer, float opacity)
        {
            renderer.GetPropertyBlock(propFogProperties);
            propFogProperties.SetFloat(PropFogOpacity, opacity);
            renderer.SetPropertyBlock(propFogProperties);
        }


        private void UpdateLampVisibility(Transform lamp, Vector3 fogCenter)
        {
            if (!lamp || !lamp.gameObject.activeInHierarchy) return;
            var visual = lamp.GetChild(0);
            var renderer = visual.GetComponent<MeshRenderer>();
            Bounds bounds = renderer.bounds;
            fogCenter.y = bounds.center.y;
            bool withinRange = bounds.SqrDistance(fogCenter) < currentRadius * currentRadius;
            renderer.enabled = withinRange;
            visual.GetComponent<MeshCollider>().enabled = withinRange;
        }

        private Transform CreateGroundCollider(string objectName)
        {
            var tile = new GameObject(objectName, typeof(BoxCollider));
            tile.layer = FogLayer;
            tile.transform.SetParent(transform, false);
            return tile.transform;
        }

        private void UpdateEnvelope(Vector3 position)
        {
            Shader.SetGlobalVector(FogCenter, walkingIntoFog ? departureFogCenter : position);
            PublishRoadFacing();
            envelope.SetVector("_RoadOrigin", new Vector4(position.x, position.z, 0f, 0f));
            SetEnvelope(envelope);
            if (leverMaterial) SetEnvelope(leverMaterial);
            if (roadsideLampMaterial) SetEnvelope(roadsideLampMaterial);
            foreach (var material in carFogMaterials.Values) SetEnvelope(material);
        }

        private void FindChapterCars()
        {
            foreach (var root in spawn.gameObject.scene.GetRootGameObjects())
            {
                if (root.name != "Vehicles") continue;
                foreach (Transform vehicle in root.transform)
                    if (vehicle.name.StartsWith("Cars_Car", System.StringComparison.OrdinalIgnoreCase) &&
                        vehicle.GetComponentInChildren<MeshFilter>())
                        carSources.Add(vehicle);
                break;
            }
        }

        private void SpawnTutorialCar(Vector3 position, Vector3 direction)
        {
            if (tutorialCar || carSources.Count == 0) return;
            var source = carSources[Random.Range(0, carSources.Count)];
            var car = new GameObject("Fog tutorial car");
            car.layer = FogLayer;
            car.transform.SetParent(transform, false);
            Bounds bounds = default;
            bool hasMesh = false;
            foreach (var sourceRenderer in source.GetComponentsInChildren<MeshRenderer>())
            {
                if (!sourceRenderer.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh || !sourceRenderer.enabled) continue;
                var part = new GameObject(sourceRenderer.name, typeof(MeshFilter), typeof(MeshRenderer));
                part.layer = FogLayer;
                part.transform.SetParent(car.transform, false);
                part.transform.localPosition = Quaternion.Inverse(source.rotation) * (sourceRenderer.transform.position - source.position);
                part.transform.localRotation = Quaternion.Inverse(source.rotation) * sourceRenderer.transform.rotation;
                part.transform.localScale = sourceRenderer.transform.lossyScale;
                part.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = part.GetComponent<MeshRenderer>();
                var materials = sourceRenderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i]) materials[i] = GetCarFogMaterial(materials[i]);
                renderer.sharedMaterials = materials;
                if (hasMesh) bounds.Encapsulate(renderer.bounds);
                else { bounds = renderer.bounds; hasMesh = true; }
            }
            if (!hasMesh) { Destroy(car); return; }

            var rotation = Quaternion.LookRotation(direction);
            var center = position + direction * (bounds.extents.z + Mathf.Max(1.8f, currentRadius * .65f));
            center.y = GroundHeight;
            if (lever)
            {
                float clearance = Mathf.Max(bounds.extents.x, bounds.extents.z) + 2f;
                if ((center - lever.position).sqrMagnitude < clearance * clearance)
                {
                    car.SetActive(false);
                    Destroy(car);
                    distanceUntilCar = 3f;
                    return;
                }
            }
            car.transform.SetPositionAndRotation(center - rotation * new Vector3(bounds.center.x, bounds.min.y, bounds.center.z), rotation);
            tutorialCarRenderers = car.GetComponentsInChildren<MeshRenderer>();
            carSpawnTime = Time.unscaledTime;
            tutorialCar = car.AddComponent<BoxCollider>();
            tutorialCar.center = bounds.center;
            tutorialCar.size = bounds.size;
            distanceUntilCar = Random.Range(13f, 21f);
        }

        private Material GetCarFogMaterial(Material source)
        {
            if (carFogMaterials.TryGetValue(source, out var material)) return material;
            material = new Material(envelope);
            material.SetFloat("_GenerateRoad", 0f);
            material.SetFloat("_UsePropMap", 1f);
            // Use an opaque depth-tested dissolve so wheels cannot draw over
            // nearer bodywork during the fade.
            material.SetFloat("_FadePropInFog", 3f);
            material.SetFloat("_GroundZWrite", 1f);
            material.renderQueue = (int)RenderQueue.AlphaTest;
            material.SetColor("_SurfaceColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : Color.gray);
            if (source.mainTexture) material.SetTexture("_PropMap", source.mainTexture);
            carFogMaterials.Add(source, material);
            return material;
        }

        private void UpdateTutorialCars(Vector3 position, Vector3 displacement)
        {
            if (!carEncounterStarted) return;
            if (tutorialCar)
            {
                if (Vector3.Distance(position, tutorialCar.ClosestPoint(position)) > currentRadius + 2f)
                {
                    tutorialCar.gameObject.SetActive(false);
                    Destroy(tutorialCar.gameObject);
                    tutorialCar = null;
                }
                return;
            }
            if (phase != Phase.Movement && phase != Phase.Inventory) return;
            distanceUntilCar -= displacement.magnitude;
            if (distanceUntilCar <= 0 && displacement.sqrMagnitude > .000001f)
                SpawnTutorialCar(position, displacement.normalized);
        }

        private void UpdateFogBeforeRendering(ScriptableRenderContext context, Camera camera)
        {
            if (cameraOwned && camera == output && player)
            {
                Vector3 fogCenter = walkingIntoFog ? departureFogCenter : player.transform.position;
                Shader.SetGlobalVector(FogCenter, fogCenter);
                Shader.SetGlobalFloat(MistTime, Time.unscaledTime);
                Shader.SetGlobalFloat(RoadDashPhase, roadDashPhase);
                PublishRoadFacing();
                for (int i = 0; i < roadsideLamps.Length; i++)
                {
                    lampFogCenters[i] = GetLampFogCenter(roadsideLamps[i]);
                    UpdateLampVisibility(roadsideLamps[i], fogCenter);
                }
                lampFogCenters[roadsideLamps.Length] = GetLampFogCenter(leverLamp);
                UpdateLampVisibility(leverLamp, fogCenter);
                if (tutorialCar)
                {
                    float opacity = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.unscaledTime - carSpawnTime) / .65f));
                    foreach (var renderer in tutorialCarRenderers) SetPropFogOpacity(renderer, opacity);
                }
                Shader.SetGlobalVectorArray(LampFogCenters, lampFogCenters);
            }
        }


        private static Vector4 GetLampFogCenter(Transform lamp)
        {
            if (!lamp || !lamp.gameObject.activeInHierarchy) return Vector4.zero;
            Vector3 bulb = lamp.TransformPoint(new Vector3(.55f, 4.67f, 0f));
            return new Vector4(bulb.x, bulb.y, bulb.z, 1f);
        }

        private void PublishRoadFacing()
        {
            Vector3 facing = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized;
            if (stripeFacing == Vector3.zero)
                stripeFacing = facing;
            float lateralAnchor = Vector3.Dot(stripeAnchor, Vector3.Cross(Vector3.up, stripeFacing));
            Shader.SetGlobalVector(RoadTextureForward, new Vector4(stripeFacing.x, stripeFacing.z, stripePhaseOffset, lateralAnchor));
            Shader.SetGlobalVector(ParkedStripe, new Vector4(parkedStripeOrigin.x, parkedStripeOrigin.z,
                parkedStripePhase, stripeParked ? parkedStripeExtent : 0f));
            Shader.SetGlobalFloat(StripeOpacity, stripeOpacity);
        }

        private void UpdateStripeReplacement(Vector3 position, Vector3 displacement)
        {
            stripeOpacity = Mathf.MoveTowards(stripeOpacity, 1f, 5f * Time.deltaTime);
            Vector3 facing = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized;
            float visibleExtent = currentRadius / .72f;
            if (!stripeParked)
            {
                if (displacement.sqrMagnitude < .000001f || Vector3.Angle(stripeFacing, facing) < 15f) return;
                parkedStripeOrigin = stripeAnchor + Vector3.Project(position - stripeAnchor, stripeFacing);
                parkedStripePhase = roadDashPhase + stripePhaseOffset;
                parkedStripeExtent = visibleExtent;
                stripeParked = true;
                return;
            }

            // Measure clearance in the same stretched space as the road fog.
            Vector3 offset = position - parkedStripeOrigin;
            Vector2 fogOffset = new Vector2(offset.x, offset.z * .72f);
            Vector2 fogAxis = new Vector2(stripeFacing.x, stripeFacing.z * .72f);
            float along = Mathf.Clamp(Vector2.Dot(fogOffset, fogAxis) / fogAxis.sqrMagnitude,
                -parkedStripeExtent, parkedStripeExtent);
            float clearance = (fogOffset - fogAxis * along).magnitude;
            float falloff = visibilityFalloff + (currentRadius - visibilityRadius) * .45f;
            if (clearance <= currentRadius - falloff * .17f) return;
            stripeFacing = facing;
            stripeAnchor = position;
            // The next dash starts 0.8 m ahead when this stripe fades in.
            stripePhaseOffset = 4.2f - roadDashPhase;
            stripeParked = false;
            stripeOpacity = 0f;
        }

        private void SetEnvelope(Material material)
        {
            material.SetFloat("_Radius", currentRadius);
            material.SetFloat("_Falloff", visibilityFalloff + (currentRadius - visibilityRadius) * .45f);
        }

        private void Cut(Vector3 center)
        {
            if (!shot)
            {
                shotYaw = Random.Range(0f, 360f);
                shotDirection = Random.value < .5f ? -1f : 1f;
                cutsUntilWideAngle = Random.Range(3, 6);
            }
            else if (--cutsUntilWideAngle == 0)
            {
                shotYaw += shotDirection * Random.Range(30f, 48f);
                cutsUntilWideAngle = Random.Range(3, 6);
            }
            else
            {
                shotYaw += shotDirection * Random.Range(7f, 14f);
            }

            shotYaw = Mathf.Repeat(shotYaw, 360f);
            float shotDistance = Random.Range(6.2f, 8f);
            Vector3 offset = Quaternion.Euler(0f, shotYaw, 0f) * new Vector3(0f, shotDistance * .58f, -shotDistance);
            SetShot("Fog fixed shot", center + offset, center + Vector3.up * .9f, 60f);
        }

        private void SetShot(string shotName, Vector3 position, Vector3 aim, float fieldOfView)
        {
            var obj = new GameObject(shotName);
            obj.transform.SetParent(transform, false);
            obj.transform.SetPositionAndRotation(position, Quaternion.LookRotation(aim - position));
            var next = obj.AddComponent<CinemachineCamera>();
            next.Priority = 5000;
            var lens = next.Lens;
            lens.FieldOfView = fieldOfView;
            next.Lens = lens;
            if (shot)
            {
                shot.enabled = false;
                Destroy(shot.gameObject);
            }
            shot = next;
        }

        private void LateUpdate()
        {
            if (!player || !cameraOwned) return;
            Vector3 position = player.transform.position;
            Vector3 delta = Vector3.ProjectOnPlane(position - previousPosition, Vector3.up);
            float turn = Vector3.SignedAngle(previousRotation * Vector3.forward, player.transform.forward, Vector3.up);
            previousPosition = position;
            previousRotation = player.transform.rotation;
            RecycleGround(position);
            currentRadius = Mathf.MoveTowards(currentRadius, targetRadius, 4f * Time.deltaTime);
            if (phase != Phase.Handoff) StreamRoadsideLight(position, delta);
            // Advance by one meter per meter traveled along the stripe.
            float roadTravel = Vector3.Dot(delta, stripeFacing);
            roadDashPhase = Mathf.Repeat(roadDashPhase + roadTravel, 5f);
            Shader.SetGlobalFloat(RoadDashPhase, roadDashPhase);
            if (phase != Phase.Handoff) UpdateStripeReplacement(position, delta);
            UpdateEnvelope(position);
            if (phase == Phase.Handoff) return;
            UpdateTutorialCars(position, delta);
            if (!inventory && UIManager.Exists) inventory = UIManager.Get<UIInventory>(true);
            bool inventoryVisible = inventory && inventory.isActiveAndEnabled;
            if (phase == Phase.Inventory) inventoryOpened |= inventoryVisible;
            if (!GameManager.Instance.IsPlaying || inventoryVisible) return;

            travel += delta.magnitude;
            if (travel >= cutEveryMeters && phase != Phase.WalkOut && !leverCloseUp)
            {
                Cut(position);
                travel = 0f;
            }

            switch (phase)
            {
                case Phase.Movement: UpdateLesson(delta, turn); break;
                case Phase.FindLever:
                    if (delta.sqrMagnitude > .000001f) PlaceLever(position, delta.normalized);
                    break;
                case Phase.PassLever: UpdateLever(position); break;
                case Phase.Inventory:
                    if (inventoryOpened)
                    {
                        PlayerMonologue.Clear(this);
                        travel = 0f;
                        phase = Phase.WalkOut;
                    }
                    break;
                case Phase.WalkOut:
                    if (travel >= .85f && delta.sqrMagnitude > .000001f)
                        StartCoroutine(Handoff(delta.normalized));
                    break;
            }
        }

        private void UpdateLesson(Vector3 delta, float turn)
        {
            if (input && input.Actions == null) return;
            int direction = step < 4 ? (alternate ? AlternateOrder[step] : step) : -1;
            if (!promptShown)
            {
                string key = CaptureBindings(step == 4 ? "Run" : step == 5 ? "Turn180" : "PrimaryAxis",
                    direction < 0 ? null : Directions[direction]);
                string instruction = step switch
                {
                    4 => $"Hold {key} while moving to run",
                    5 => $"{key} — Turn 180°",
                    _ => $"{key} — {(alternate ? AlternateInstructions : TankInstructions)[direction]}"
                };
                PlayerMonologue.ShowUntilCleared(this, instruction);
                if (step == 1)
                {
                    carEncounterStarted = true;
                    SpawnTutorialCar(player.transform.position, Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized);
                }
                released = !BindingHeld();
                promptShown = true;
                return;
            }

            bool held = BindingHeld();
            if (!held) released = true;
            if (step == 5)
            {
                if (released && held) acceptedTurn = true;
                if (acceptedTurn && player.StateController.CurrentState is PlayerStateTurn180)
                {
                    targetRadius += radiusGrowthPerLesson;
                    AdvanceLesson();
                }
                return;
            }
            if (!released || !held || !(player.StateController.CurrentState is PlayerStateMotion)) return;

            Vector2 axis = movement.InputAxis;
            float forward = Vector3.Dot(delta, player.transform.forward);
            bool moved = delta.sqrMagnitude > .000001f;
            bool demonstrated = step == 4 ? moved && movement.IsRunning : direction switch
            {
                0 => axis.y > .25f && (alternate ? moved : forward > .0001f),
                1 => axis.x < -.25f && (alternate ? moved : turn < -.01f),
                2 => axis.x > .25f && (alternate ? moved : turn > .01f),
                _ => axis.y < -.25f && (alternate ? moved : forward < -.0001f)
            };
            float requiredSeconds = demonstrationSeconds * (step == 4 ? .5f : direction == 0 ? 1f : .25f);
            if (demonstrated)
            {
                float gained = Mathf.Min(Time.deltaTime, requiredSeconds - progress);
                progress += gained;
                targetRadius += radiusGrowthPerLesson * (gained / requiredSeconds);
            }
            if (progress >= requiredSeconds) AdvanceLesson();
        }

        private void AdvanceLesson()
        {
            step++;
            progress = 0f;
            promptShown = false;
            if (step >= (alternate ? 5 : 6))
            {
                PlayerMonologue.Clear(this);
                phase = Phase.FindLever;
            }
        }

        private string CaptureBindings(string name, string part)
        {
            bindings.Clear();
            var action = input?.Actions?.asset.FindAction("Gameplay/" + name);
            var keyboard = Keyboard.current;
            if (action != null && keyboard != null)
            {
                string display = null;
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    var binding = action.bindings[i];
                    string path = binding.effectivePath;
                    if ((part != null && part != binding.name) || string.IsNullOrEmpty(path) ||
                        !path.StartsWith("<Keyboard>/", System.StringComparison.OrdinalIgnoreCase)) continue;
                    var key = keyboard.TryGetChildControl<ButtonControl>(path.Substring("<Keyboard>/".Length));
                    if (key == null) continue;
                    bindings.Add(key);
                    display ??= action.GetBindingDisplayString(i);
                }
                if (!string.IsNullOrEmpty(display)) return display;
            }
            if (keyboard != null)
            {
                bindings.Add(part switch
                {
                    "up" => keyboard.wKey, "left" => keyboard.aKey, "right" => keyboard.dKey,
                    "down" => keyboard.sKey,
                    _ => name switch { "Run" => keyboard.leftShiftKey, "Interact" => keyboard.eKey, _ => keyboard.qKey }
                });
                return bindings[0].displayName;
            }
            return name;
        }

        private bool BindingHeld()
        {
            foreach (var key in bindings)
                if (key.isPressed) return true;
            return false;
        }

        private void PlaceLever(Vector3 playerPosition, Vector3 direction)
        {
            leverDirection = direction;
            leverMaterial = new Material(envelope);
            leverMaterial.SetFloat("_GenerateRoad", 0f);
            leverMaterial.SetColor("_SurfaceColor", new Color(.18f, .12f, .08f));
            lever = new GameObject("Tutorial control lever").transform;
            lever.SetParent(transform, false);
            Vector3 location = playerPosition + direction * (targetRadius + .85f);
            location.y = GroundHeight;
            if (tutorialCar && Vector3.Distance(location, tutorialCar.ClosestPoint(location)) < 2f)
            {
                Vector3 right = Vector3.Cross(Vector3.up, direction);
                // Keep both the lever and its lamp clear of the parked car.
                while (Vector3.Distance(location, tutorialCar.ClosestPoint(location)) < 2f)
                    location += right * .75f;
            }
            lever.SetPositionAndRotation(location, Quaternion.LookRotation(direction));
            if (roadsideLamps[0])
            {
                var lamp = leverLamp = new GameObject("Streetlight above control lever").transform;
                lamp.SetParent(lever, false);
                // The authored bulb extends 0.55 m from the prefab root.
                lamp.localPosition = Vector3.left * .55f;
                Instantiate(roadsideLamps[0].GetChild(0), lamp, false);
            }
            leverSupport = CreateGroundCollider("Lever ground reserve");
            leverSupport.localScale = new Vector3(TileSize, 1f, TileSize);
            leverSupport.position = new Vector3((Mathf.Floor(location.x / TileSize) + .5f) * TileSize,
                GroundHeight - .5f, (Mathf.Floor(location.z / TileSize) + .5f) * TileSize);
            leverSupport.gameObject.SetActive(false);
            var visual = new GameObject("Electrical box lever", typeof(MeshFilter), typeof(MeshRenderer));
            visual.layer = FogLayer;
            visual.transform.SetParent(lever, false);
            if (leverMesh)
            {
                visual.GetComponent<MeshFilter>().sharedMesh = leverMesh;
                visual.GetComponent<MeshRenderer>().sharedMaterial = leverMaterial;
                Bounds bounds = leverMesh.bounds;
                float scale = .65f / Mathf.Max(.001f, bounds.size.magnitude);
                visual.transform.localScale = Vector3.one * scale;
                visual.transform.localPosition = Vector3.up * .8f - bounds.center * scale;
            }
            var stand = CreatePrimitive(PrimitiveType.Cube, "Lever stand", leverMaterial, false);
            stand.SetParent(lever, false);
            stand.localPosition = Vector3.up * .28f;
            stand.localScale = new Vector3(.28f, .56f, .25f);

            lever.gameObject.layer = LayerMask.NameToLayer("InteractionSystem");
            var trigger = lever.gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = Vector3.up * .55f;
            trigger.size = new Vector3(1.1f, 1.1f, 1.1f);
            var interaction = lever.gameObject.AddComponent<Interactive>();
            leverInteractionData = ScriptableObject.CreateInstance<InteractionData>();
            leverInteractionData.RotateToInteractive = false;
            interaction.SetInteractionData(leverInteractionData);
            interaction.SetPromptText("Switch control type");
            interaction.CanReachFrom = position =>
                Vector3.ProjectOnPlane(position - lever.position, Vector3.up).sqrMagnitude <= 1.3f * 1.3f;
            interaction.OnInteract = new OnInteractionEvent();
            interaction.OnInteract.AddListener(_ => ToggleLeverMode());
            phase = Phase.PassLever;
        }


        private void UpdateLever(Vector3 position)
        {
            Vector3 offset = Vector3.ProjectOnPlane(position - lever.position, Vector3.up);
            float distance = offset.magnitude;
            float along = Vector3.Dot(offset, leverDirection);
            leverApproached |= distance < currentRadius || (along >= 0f && distance < currentRadius * 2f);
            if (!leverRevealed && leverApproached)
            {
                leverRevealed = true;
                targetRadius = Mathf.Max(targetRadius, leverVisibilityRadius);
            }
            if (!leverCloseUp && distance <= 2.4f)
            {
                leverCloseUp = true;
                Vector3 side = Vector3.Cross(Vector3.up, leverDirection);
                Vector3 cameraPosition = lever.position + side * 1.8f - leverDirection * 1.2f + Vector3.up * 1.5f;
                SetShot("Fog lever close-up", cameraPosition, lever.position + Vector3.up * .72f, 55f);
                travel = 0f;
            }
            else if (leverCloseUp && distance >= 3f)
            {
                leverCloseUp = false;
                Cut(position);
                travel = 0f;
            }
            if (!leverApproached || along <= 0f || distance < targetRadius) return;
            lever.gameObject.SetActive(false);
            leverSupport.gameObject.SetActive(false);
            phase = Phase.Inventory;
            PlayerMonologue.ShowUntilCleared(this, "Press I to open the inventory, then close it to continue.");
        }

        private void ToggleLeverMode()
        {
            if (phase != Phase.PassLever || !movement.MovementTypeSetting) return;
            alternate = !IsAlternate();
            SettingsManager.Instance.Set(movement.MovementTypeSetting,
                (alternate ? PlayerMovementType.Alternate : PlayerMovementType.Tank).ToString());
            SettingsManager.Instance.SaveAndApply();
            string up = CaptureBindings("PrimaryAxis", "up");
            string left = CaptureBindings("PrimaryAxis", "left");
            string down = CaptureBindings("PrimaryAxis", "down");
            string right = CaptureBindings("PrimaryAxis", "right");
            string run = CaptureBindings("Run", null);
            string recap = alternate ? $"Alternate: {up} up · {left} left · {down} down · {right} right · {run} + move to run" :
                $"Tank: {up} forward · {left}/{right} turn · {down} back · {run} + move to run · {CaptureBindings("Turn180", null)} turn 180°";
            PlayerMonologue.ShowUntilCleared(this, recap, 4f);
        }

        private IEnumerator Handoff(Vector3 walkingDirection)
        {
            phase = Phase.Handoff;
            if (cameraMist) cameraMist.gameObject.SetActive(false);
            cover = CreateFogOverlay("Fog handoff cover", 30000);

            departureFogCenter = player.transform.position;
            walkingIntoFog = true;
            // Keep the current fixed shot while the player walks out of it.
            float departureDistance = Mathf.Max(3.5f, currentRadius * .8f);
            float hidden = 0f;
            while (hidden < 1f)
            {
                Vector3 traveled = Vector3.ProjectOnPlane(player.transform.position - departureFogCenter, Vector3.up);
                hidden = Mathf.Clamp01(traveled.magnitude / departureDistance);
                AtmosphericFog.TutorialWalkoutFog = Mathf.SmoothStep(0f, 1f, hidden);
                SetCoverAlpha(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, 1f, hidden)));
                yield return null;
            }

            player.Disable(this);
            playerLockedForReveal = true;
            Vector3 destination = spawn.transform.position;
            Vector3 shift = destination - player.transform.position;
            PlacePlayer(destination, spawn.transform.rotation);
            float roadHeight = BeginRoadDissolve(destination, shift, walkingDirection);
            walkingIntoFog = false;
            RestoreCamera();
            AtmosphericFog.BeginTutorialDispersal(output, FogColor);

            // Let the authored camera volumes register at the road entry,
            // then cut while the fog is still at full strength.
            yield return new WaitForFixedUpdate();
            if (shot) shot.enabled = false;
            if (brain)
            {
                if (brain.IsBlending) brain.ActiveBlend = null;
                brain.ManualUpdate();
            }

            float elapsed = 0f;
            float duration = Mathf.Max(roadRevealSeconds, fogRevealDelay + revealSeconds);
            while (elapsed < duration)
            {
                Vector3 position = player.transform.position;
                groundSurface.position = new Vector3(position.x, roadHeight, position.z);
                Shader.SetGlobalVector(FogCenter, position);
                envelope.SetFloat("_RoadReveal", Mathf.Clamp01(elapsed / roadRevealSeconds));
                float reveal = Mathf.Clamp01((elapsed - fogRevealDelay) / revealSeconds);
                float eased = Mathf.SmoothStep(0f, 1f, reveal);
                AtmosphericFog.TutorialDispersal = eased;
                SetCoverAlpha(1f - eased);
                yield return null;
                elapsed += Time.deltaTime;
            }

            AtmosphericFog.TutorialDispersal = 1f;
            SetCoverAlpha(0f);
            ReleasePlayer();
            Destroy(gameObject);
        }

        private void ReleasePlayer()
        {
            if (!playerLockedForReveal) return;
            playerLockedForReveal = false;
            if (player) player.Enable(this);
        }

        private float BeginRoadDissolve(Vector3 approach, Vector3 shift, Vector3 direction)
        {
            int mask = oldMask & ~LayerMask.GetMask("Player", "InteractionSystem") & ~(1 << FogLayer);
            float height = Physics.Raycast(approach + Vector3.up, Vector3.down, out var ground, 2.5f,
                mask, QueryTriggerInteraction.Ignore) ? ground.point.y + .025f : approach.y + .025f;
            groundSurface.position = new Vector3(approach.x, height, approach.z);
            groundSurface.gameObject.layer = (oldMask & 1) != 0 ? 0 : FogLayer;
            if ((oldMask & 1) == 0) groundSurface.gameObject.SetActive(false);
            envelope.SetVector("_RoadOffset", new Vector4(-shift.x, -shift.z, 0f, 0f));
            envelope.SetVector("_RoadRevealDirection", new Vector4(direction.x, direction.z, 0f, 0f));
            envelope.SetFloat("_RoadOverlay", 1f);
            envelope.SetFloat("_GroundZWrite", 0f);
            envelope.renderQueue = (int)RenderQueue.Transparent;
            Shader.SetGlobalVector(FogCenter, approach);
            return height;
        }


        private Image CreateFogOverlay(string overlayName, int sortingOrder)
        {
            var canvasObject = new GameObject(overlayName, typeof(Canvas));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var image = new GameObject("Fog", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(canvas.transform, false);
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            image.raycastTarget = false;
            image.color = new Color(FogColor.r, FogColor.g, FogColor.b, 0f);
            return image;
        }


        private void SetCoverAlpha(float alpha) => cover.color = new Color(FogColor.r, FogColor.g, FogColor.b, alpha);

        private void RestoreCamera()
        {
            if (!cameraOwned) return;
            cameraOwned = false;
            foreach (var bank in groundMist)
                if (bank) bank.gameObject.SetActive(false);
            AtmosphericFog.TutorialWalkoutFog = 0f;
            RenderPipelineManager.beginCameraRendering -= UpdateFogBeforeRendering;
            System.Array.Clear(lampFogCenters, 0, lampFogCenters.Length);
            Shader.SetGlobalVectorArray(LampFogCenters, lampFogCenters);
            if (fill) fill.enabled = false;
            if (AtmosphericFog.PlayerEnvelopeCamera == output) AtmosphericFog.PlayerEnvelopeCamera = null;
            if (output)
            {
                output.cullingMask = oldMask;
                output.clearFlags = oldClear;
                output.backgroundColor = oldBackground;
            }
            if (cameraData) cameraData.renderPostProcessing = oldPostProcessing;
            foreach (var item in playerLayers)
                if (item.Object) item.Object.layer = item.Layer;
        }

        private void OnDestroy()
        {
            if (awaitingEntryFade)
                MessageBuffer<SceneTransitionEndMessage>.Unsubscribe(OnMistEntryComplete);
            if (cameraMist) Destroy(cameraMist.gameObject);
            if (cameraMistMaterial) Destroy(cameraMistMaterial);
            if (groundMistMaterial) Destroy(groundMistMaterial);
            ReleasePlayer();
            AtmosphericFog.EndTutorialDispersal(output);
            RestoreCamera();
            if (brain)
            {
                brain.DefaultBlend = oldBlend;
                brain.CustomBlends = oldCustomBlends;
            }
            PlayerMonologue.Clear(this);
            if (envelope) Destroy(envelope);
            if (leverMaterial) Destroy(leverMaterial);
            if (roadsideLampMaterial) Destroy(roadsideLampMaterial);
            foreach (var material in carFogMaterials.Values) Destroy(material);
            if (leverInteractionData) Destroy(leverInteractionData);
        }
    }
}
