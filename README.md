# zero-to-hero-AI


                      ,i1i1t1;i1t1i.                        karam@hammouda ────────────────────────
                .,,;f8@80GCC00080LG0t11i;:.                 School .... UBC · CompE '27
             ,;LGC080CG8@@@0G0@@@880008@808C,               Intern .... Hexaware · AI Engineer
          .L8880G0GC0@@@@@@@@@8@@@@@880GG8800G;             Thesis .... quantized physical AI
         ;088888@88@@@@@@@@@800@@@@@@888@@@88088C;          ─ Shipped ──────────────────────────────
       i0@00@@@808@@@@@@@@@8@@@@@@@@@@8@@88800000t          Edge RL ... distilled INT8 on Pi
      :808808@@@@@@@@@@@@@@@@@@@@@@@@@@@@@808@@88f,         Vision .... YOLO teacher → student
     ,C808@@8@@@@@88@@008@@@@@@@@@@@888@@@@@@@@8888L,       Quantum ... hybrid quantum neurons
     t@@88@@@@8LfLCCCCGG88G08008@GC000G0CC0@@@@@@@80:       Robotics .. Battle bot CV
     :L@@@@@@@Li11ii11fLftffCGGCf111i;;ii1L8@@@@@8@t        Photonics . Photonic Integrated Circuit
       t@@@@8tL088@@88800LtttttfCCGG00GG0C1L@@@@@0f.        Agents .... self-improving loop + RAG
        iL8@1,;iifLCGGGGGCt111fCGGGGCftt1tii0@@@@i          ─ Stack ────────────────────────────────
         ;LL;:1LG00@@8880fii1;tC088@@@CGC1;:fGfi            Languages . Python · TS · C++
         :Lf::i;1tffffff1;i1i;;itfLLLLf1ii;:tf              ML ........ PyTorch · SB3 · LangGraph
          :f;:ii1tttt11ii;iii;;;ii11111iii:1i               Edge ...... Jetson · Pi · ROS2 · ONNX
           :ii;ii1i1tf1i111t1;ii;1t1iiiiii;i,               Web ....... FastAPI · React · AWS
             ;t;;;i1111tCCLLffCL1i1111ii;i:                 ─ Find me ──────────────────────────────
             :fiiiiLCCLLLLLLCLLLLLLfiiiiif,                 GitHub .... karamh5
              ;L1tfC0GCCCGGGGGGCLLGCft11f:                  Email  .... karam.mouda@gmail.com
               :LtfLftttfffffft1ttfLf1tf,                   
               

This is where I build things with AI: real projects, end to end, each one a
step past the last. Some are small experiments, some turn into full systems
with actual hardware behind them. Every project lives in its own repository
with its own README. This page is the front door.

## Projects

- **[EchoProof](https://github.com/karamh5/EchoProof)** — a compliance
  assurance layer for voice AI agents. It takes a transcript of a conversation
  an agent had, pulls the governing rule out of a real policy corpus, and
  issues a verdict with the exact section cited, the rule text quoted, and an
  audio clip of the sentence, all in a hash-chained evidence log that renders
  to a single self-contained HTML report. Citation precision runs 0.75 to
  0.83, with zero false positives on the compliant control across three runs.
  Built as the foundational project of the Hexaware AI Launchpad.

- **[WildSense](https://github.com/karamh5/WildSense)** — edge-AI wildfire
  risk detection on a Raspberry Pi. A sensor node that learns its own baseline
  instead of relying on a hardcoded threshold, with a simulated fleet showing
  how it would federate across many nodes.

- **[Shadowbox](https://github.com/karamh5/Shadowbox)** — box a 3D game with
  your body. A webcam and a Raspberry Pi read your punches with an INT8
  classifier, and the opponent is a PPO policy distilled to 10.6 KB with an
  out-of-distribution safety monitor.

- **[NEXUS](https://github.com/karamh5/NEXUS)** — a black-and-white lifestyle
  app I open from my phone. Study, gym, French, chess, reading and the daily
  plan each get their own section, and every log lives in the app's own
  database.

- **[VisDrone-detection](https://github.com/karamh5/VisDrone-detection)** —
  YOLO11 object detection on VisDrone, a drone-camera dataset full of tiny,
  densely packed objects.

- **[LSTM-benchmark](https://github.com/karamh5/LSTM-benchmark)** — two
  time-series models side by side. A Transformer classifies engine-sensor
  faults on FordA, and an LSTM forecasts temperature 12 hours ahead on the
  Jena Climate data.

- **[RoboStrike](https://github.com/karamh5/RoboStrike)** — computer vision
  for HEAT Robotics' RoboMaster battle robot: YOLO detection of armor plates
  and plate numbers, trained in three stages.

- **[Echo](https://github.com/karamh5/Echo)** — an interactive 3D AI version
  of me, with EchoProof as its guardrail.

More projects will land here over time!
