using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class DeliveryAudio : MonoBehaviour
{
    private CarController car;
    private DeliveryOrderRoute route;
    private AudioSource engine;
    private AudioSource cues;
    private AudioClip orderDelivered;
    private AudioClip victory;
    private bool finished;

    public void Initialize(CarController carController, DeliveryOrderRoute deliveryRoute)
    {
        if (route == deliveryRoute) return;

        Unsubscribe();
        car = carController;
        route = deliveryRoute;

        if (engine == null)
        {
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeSlider.VolumeKey, 1f));
            engine = AddSource();
            engine.clip = Resources.Load<AudioClip>("DeliveryAudio/Engine");
            engine.loop = true;
            engine.volume = 0.18f;

            cues = AddSource();
            orderDelivered = Resources.Load<AudioClip>("DeliveryAudio/OrderDelivered");
            victory = Resources.Load<AudioClip>("DeliveryAudio/Victory");
        }

        finished = route.AllOrdersCompleted;
        if (isActiveAndEnabled) Subscribe();
    }

    private AudioSource AddSource()
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        return source;
    }

    private void OnEnable()
    {
        if (route != null) Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
        StopAllCoroutines();
        if (engine != null) engine.Stop();
        if (cues != null) cues.Stop();
    }

    private void Subscribe()
    {
        route.OnOrderCompleted += OnOrderCompleted;
        route.AllDeliveriesCompleted += OnAllDeliveriesCompleted;
        if (!finished && engine.clip != null) engine.Play();
    }

    private void Unsubscribe()
    {
        if (route == null) return;
        route.OnOrderCompleted -= OnOrderCompleted;
        route.AllDeliveriesCompleted -= OnAllDeliveriesCompleted;
    }

    private void Update()
    {
        if (finished || engine == null || !engine.isPlaying) return;

        float speed = car.EngineSpeedRatio;
        float load = car.EngineLoad;
        float smoothing = 1f - Mathf.Exp(-6f * Time.deltaTime);
        engine.pitch = Mathf.Lerp(engine.pitch, 0.85f + 0.78f * speed + 0.34f * load, smoothing);
        engine.volume = Mathf.Lerp(engine.volume, 0.18f + 0.14f * speed + 0.12f * load, smoothing);
    }

    private void OnOrderCompleted(int completed, int total)
    {
        if (orderDelivered != null) PlayCue(orderDelivered, 0.45f);
    }

    private void OnAllDeliveriesCompleted()
    {
        if (finished) return;
        finished = true;
        engine.Stop();
        if (victory != null) StartCoroutine(PlayVictory());
    }

    private IEnumerator PlayVictory()
    {
        if (orderDelivered != null && cues.clip == orderDelivered)
            yield return new WaitForSecondsRealtime(orderDelivered.length);
        PlayCue(victory, 0.55f);
    }

    private void PlayCue(AudioClip clip, float volume)
    {
        cues.clip = clip;
        cues.volume = volume;
        cues.Play();
    }
}
