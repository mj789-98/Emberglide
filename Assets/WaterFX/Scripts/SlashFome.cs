using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SlashFome : MonoBehaviour
{
    public GameObject Splash;
    public GameObject Fome;
    public float SplashDeform = 100f;
    public float SplashDownSpeed = 0.5f;
    public float FoamFalloff=0.1f;
    public float SpredSpeed;
    public float SplashSpeed = 0.2f;
    public float FalloffSpeed;
    public float FallOff;
    private float D;
    private float F = 1;
    private Transform Cam;

    private void Start()
    {
        Cam = GameObject.FindGameObjectWithTag("MainCamera").transform;
        D = SplashDeform;
    }
    void Update()
    {

        Vector3 scaleChange = new Vector3(SpredSpeed, 0f, SpredSpeed);
        Vector3 scaleChange2 = new Vector3(SplashSpeed, SplashSpeed, SplashSpeed);
        if (FalloffSpeed > 0.01)
        {
            if (D > 0.03)
            {
                D -= FallOff * Time.deltaTime;
            }
            FalloffSpeed -= 0.3f * Time.deltaTime;
            Splash.transform.localScale += scaleChange2;
            Splash.transform.LookAt(Cam);
            Splash.transform.Translate(Vector3.down* SplashDownSpeed *Time.deltaTime);
            Fome.transform.localScale += scaleChange2;
            if (F > 0.03)
            {
                F -= FoamFalloff * Time.deltaTime;
            }
            Splash.GetComponent<Renderer>().material.SetFloat("_BumpAmt", D);
            Fome.GetComponent<Renderer>().material.SetFloat("_Fade", F);
        }
        if (FalloffSpeed < 0.01)
        {
            Destroy(this.gameObject);
        }
    }
}
