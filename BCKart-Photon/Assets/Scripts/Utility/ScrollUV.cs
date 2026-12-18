using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ScrollUV : MonoBehaviour
{
	public string textureTarget;
	new public Renderer renderer;
	public Vector2 scroll = Vector2.up;
	public float quantization = 0;

	private void Reset()
	{
		renderer = GetComponent<Renderer>();
		textureTarget = "_BaseMap";
	}

	private void Awake()
	{
		// URP shaders sample _BaseMap; _MainTex only exists for compatibility and isn't used for rendering
		if (textureTarget == "_MainTex" && renderer.sharedMaterial.HasProperty("_BaseMap"))
		{
			textureTarget = "_BaseMap";
		}
	}

    private void Update()
	{
		renderer.material.SetTextureOffset(textureTarget, scroll * (quantization == 0 ? Time.time : quantization * (int)(Time.time/quantization)));
	}
}
