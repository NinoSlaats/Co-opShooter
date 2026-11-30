using UnityEngine;

// Munitiekist: vul de munitie van je huidige wapen helemaal bij voor punten.
// Wordt automatisch neergezet door de ArenaBuilder (als je de Mystery Box gebruikt).
public class AmmoStation : BuyStation
{
    public int price = 500;

    public override Color MapColor => new Color(1f, 0.85f, 0.3f);

    public static AmmoStation Create(Vector3 position, Quaternion rotation, Transform parent)
    {
        GameObject go = new GameObject("Munitiekist");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        AmmoStation a = go.AddComponent<AmmoStation>();
        a.BuildVisual();
        return a;
    }

    public override string GetPrompt(PlayerMovement p, out bool affordable)
    {
        Gun gun = p.GetComponentInChildren<Gun>();
        if (gun == null || gun.CurrentWeapon == null) { affordable = false; return ""; }
        if (gun.IsFullOnAmmo(gun.CurrentWeapon)) { affordable = false; return "je munitie is al vol"; }

        int points = GameManager.Instance != null ? GameManager.Instance.Points : 0;
        affordable = points >= price;
        return $"munitie voor {gun.CurrentWeapon.weaponName} kopen ({price} punten)";
    }

    public override void TryBuy(PlayerMovement p)
    {
        Gun gun = p.GetComponentInChildren<Gun>();
        if (gun == null || gun.CurrentWeapon == null || GameManager.Instance == null) return;

        if (gun.IsFullOnAmmo(gun.CurrentWeapon))
        {
            p.ShowMessage("Je munitie is al vol");
            return;
        }
        if (!GameManager.Instance.SpendPoints(price, p))
        {
            p.ShowMessage("Niet genoeg punten!");
            SoundManager.Play(Sfx.Empty, transform.position);
            return;
        }

        gun.RefillAmmo(gun.CurrentWeapon);
        p.ShowMessage("Munitie bijgevuld!");
        SoundManager.Play(Sfx.Reload, transform.position);
    }

    void BuildVisual()
    {
        Material box = Gun.MakeColorMaterial(new Color(0.28f, 0.32f, 0.18f), false);
        Material stripe = Gun.MakeColorMaterial(new Color(1f, 0.8f, 0.2f), true);

        GameObject crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crate.name = "Kist";
        crate.transform.SetParent(transform, false);
        crate.transform.localPosition = new Vector3(0f, 0.4f, 0f);
        crate.transform.localScale = new Vector3(1.2f, 0.8f, 0.7f);
        crate.GetComponent<Renderer>().sharedMaterial = box;

        Part(new Vector3(0f, 0.4f, 0f), new Vector3(1.22f, 0.1f, 0.72f), stripe);
        for (int i = -2; i <= 2; i++)
        {
            Part(new Vector3(i * 0.18f, 0.92f, 0f), new Vector3(0.08f, 0.24f, 0.08f), stripe); // kogels bovenop
        }

        GameObject lightGo = new GameObject("Gloed");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.3f, 0.4f);
        Light l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.8f, 0.3f);
        l.range = 4f;
        l.intensity = 1.5f;
        l.shadows = LightShadows.None;
    }

    void Part(Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cube);
        DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(transform, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        p.GetComponent<Renderer>().sharedMaterial = mat;
    }
}
