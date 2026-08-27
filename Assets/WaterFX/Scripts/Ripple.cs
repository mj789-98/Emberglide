using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Ripple : MonoBehaviour
{
    public float SpredSpeed;
    public float FalloffSpeed;
    public float FallOff;
    private float D;
    //public Material Mat;

    void Update()
    {
        Vector3 scaleChange = new Vector3(SpredSpeed, 0f, SpredSpeed);
        if (FalloffSpeed > 0.01)
        {
            D = Mathf.Lerp(0, FallOff, FalloffSpeed);
            FalloffSpeed -= 0.3f * Time.deltaTime;
            this.transform.localScale += scaleChange;
            GetComponent<Renderer>().material.SetFloat("_BumpAmt", D);
        }
        if (FalloffSpeed < 0.01)
        {
            Destroy(this.gameObject);
        }
    }
}
