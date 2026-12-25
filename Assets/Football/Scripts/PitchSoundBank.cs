using System;

/// <summary>Original pitch Foley. Each impact uses separate body and surface resonances.</summary>
internal sealed class PitchSoundBank
{
    public const int Rate = 24000;
    public const int Variants = 5;
    public enum Sound { Step, Touch, Pass, Shot, Glove, Bounce, Shoulder, Landing, Whistle, HalfTime, FullTime, Tackle, Slide }
    public readonly float[][] impacts = new float[((int)Sound.Slide + 1) * Variants][];

    public PitchSoundBank(float[] whistle = null, float[] halfTime = null, float[] fullTime = null)
    {
        foreach (Sound type in Enum.GetValues(typeof(Sound)))
            for (int i = 0; i < Variants; i++)
            {
                var recording = type switch {
                    Sound.Whistle => whistle,
                    Sound.HalfTime => halfTime,
                    Sound.FullTime => fullTime,
                    _ => null,
                };
                impacts[(int)type * Variants + i] = recording ?? Impact(type, i);
            }
    }

    static float[] Impact(Sound type, int variant)
    {
        if (type == Sound.Whistle) return Whistle(variant);
        if (type == Sound.HalfTime || type == Sound.FullTime)
            return PeriodWhistle(variant,type == Sound.FullTime);
        if (type == Sound.Touch || type == Sound.Tackle || type == Sound.Slide)
            return GroundContact(type,variant);
        var rng = new Random(71971 + (int)type * 307 + variant * 19);
        float f = .93f + (float)rng.NextDouble() * .14f;
        // Duration, resonant shell, shell decay, turf/leather level, surface decay, surface band.
        var (length, tone, decay, grit, gritDecay, band) = type switch
        {
            Sound.Step => (.145f, 59f, 21f, .50f, 21f, 870f),
            Sound.Pass => (.145f, 109f, 30f, .29f, 32f, 1350f),
            Sound.Shot => (.195f, 96f, 22f, .34f, 25f, 1740f),
            Sound.Glove => (.139f, 73f, 24f, .38f, 25f, 950f),
            Sound.Bounce => (.125f, 113f, 34f, .25f, 34f, 640f),
            Sound.Shoulder => (.148f, 65f, 33f, .40f, 30f, 1150f),
            _ => (.205f, 53f, 17f, .52f, 16f, 660f)
        };
        var sample = new float[(int)(length * Rate)];
        var surface = new Resonance(band * f, .73f);
        var edge = new Resonance(2200f * f, .60f);
        double phase = 0;
        for (int i = 0; i < sample.Length; i++)
        {
            double t = i / (double)Rate;
            phase += (tone * f + tone * .69 * Math.Exp(-85 * t)) * (2 * Math.PI / Rate);
            float noise = (float)(rng.NextDouble() * 2 - 1);
            double shell = (.53 * Math.Sin(phase) + .19 * Math.Sin(phase * 2.71) * Math.Exp(-27 * t)) *
                Math.Exp(-decay * t);
            float surfaceSound = surface.Process(noise);
            double grains = surfaceSound * grit * Math.Exp(-gritDecay * t);
            double crack = edge.Process(noise) * .18 * Math.Exp(-115 * t);
            // Breaking turf and clothing have a short, quieter second part of the impact.
            if (type == Sound.Step || type == Sound.Landing)
            {
                double scuff = t - (.027 + variant * .003);
                if (scuff > 0) grains += grit * .20 * surfaceSound *
                    (1 - Math.Exp(-200 * scuff)) * Math.Exp(-21 * scuff);
            }
            double edgeWindow = Math.Min(1, t * 650) * Math.Min(1, (length - t) * 125);
            sample[i] = (float)((shell + grains + crack) * edgeWindow);
        }
        return sample;
    }

    static float[] GroundContact(Sound type, int variant)
    {
        // A cushion or a challenge has a deadened contact and turf movement.
        // Leave the ringing ball shell and sharp release transient to kicks.
        var (length, attack, thumpBand, brushBand, thump, brush, decay) = type switch
        {
            Sound.Touch => (.065f, .003f, 560f, 1170f, .27f, .15f, 48f),
            Sound.Tackle => (.108f, .004f, 405f, 1660f, .36f, .31f, 30f),
            _ => (.167f, .014f, 335f, 1350f, .22f, .49f, 19f),
        };
        var samples = new float[(int)(length * Rate)];
        var rng = new Random(35467 + (int)type * 193 + variant * 31);
        float shift = .91f + .18f * (float)rng.NextDouble();
        var leather = new Resonance(thumpBand * shift, .75f);
        var turf = new Resonance(brushBand * shift, .62f);
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)(2 * rng.NextDouble() - 1);
            double envelope = Math.Min(1, t / attack) * Math.Min(1, (length - t) * 160);
            double impact = thump * leather.Process(noise) * Math.Exp(-decay * 1.7 * t);
            double scrape = brush * turf.Process(noise) * Math.Exp(-decay * t);
            samples[i] = (float)(envelope * (impact + scrape));
        }
        return samples;
    }

    static float[] PeriodWhistle(int variant, bool final)
    {
        var shortBlast = Whistle(variant,.137);
        var lastBlast = Whistle(variant,final ? .35 : .22);
        int spacing = (int)(Rate * .245);
        int finish = spacing * (final ? 2 : 1);
        var samples = new float[finish + lastBlast.Length];
        shortBlast.CopyTo(samples,0);
        if (final) shortBlast.CopyTo(samples,spacing);
        lastBlast.CopyTo(samples,finish);
        return samples;
    }

    static float[] Whistle(int variant, double length = .295)
    {
        double duration = length + variant * .012;
        var sample = new float[(int)(duration * Rate)];
        var rng = new Random(39227 + variant * 53);
        var air = new Resonance(3860f, 1.5f);
        double phase = 0;
        for (int i = 0; i < sample.Length; i++)
        {
            double t = i / (double)Rate;
            double flutter = Math.Sin(2 * Math.PI * (22 + variant) * t);
            double pitch = 2730 + 38 * variant + 97 * (1 - Math.Exp(-48 * t)) + 27 * flutter;
            phase += 2 * Math.PI * pitch / Rate;
            double envelope = Math.Min(1, 105 * t) * Math.Min(1, 43 * (duration - t));
            float breath = air.Process((float)(2 * rng.NextDouble() - 1));
            double tone = .51 * Math.Sin(phase) + .15 * Math.Sin(phase * 2) + .025 * Math.Sin(phase * 3);
            sample[i] = (float)(envelope * ((.78 + .22 * flutter) * tone + .065 * breath));
        }
        return sample;
    }

    struct Resonance
    {
        readonly float a, b, feed;
        float first, second, priorInput, olderInput;
        public Resonance(float center, float q)
        {
            float wave = center * (2 * MathF.PI / Rate);
            float alpha = MathF.Sin(wave) / (2 * q);
            feed = alpha / (1 + alpha);
            a = (2 * MathF.Cos(wave)) / (1 + alpha);
            b = -(1 - alpha) / (1 + alpha);
            first = second = priorInput = olderInput = 0;
        }

        public float Process(float input)
        {
            float next = feed * (input - olderInput) + a * first + b * second;
            second = first;
            first = next;
            olderInput = priorInput;
            priorInput = input;
            return next;
        }
    }
}
