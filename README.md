# 🎈 Unity Balloon Pop Game – MediaPipe Hand Tracking

An interactive Augmented Reality-inspired game developed using **Unity and MediaPipe**. Players can pop virtual balloons using real-time hand tracking through a webcam, without requiring a physical controller or touchscreen.

## 🎮 Project Overview

The Balloon Pop Game uses computer vision and hand landmark detection to create an interactive gaming experience.

The application captures the player's hand through a webcam, tracks the index fingertip in real time, and maps its position to the game screen. Players can interact with and pop balloons by moving their index finger over them.

## ✨ Features

- **Real-Time Hand Tracking:** Detects and tracks the player's hand using MediaPipe.
- **Index Fingertip Detection:** Uses the index finger tip as the primary interaction point.
- **Webcam Integration:** Captures live video from the computer's webcam.
- **Interactive Balloon Popping:** Pop balloons by moving your fingertip over them.
- **Unity-Based Interface:** Interactive game environment developed in Unity.
- **Computer Vision Integration:** Combines Unity with MediaPipe hand landmark detection.

## 🛠️ Technologies Used

| Technology | Purpose |
|---|---|
| Unity 2022.3.33f1 | Game development |
| C# | Game logic and interaction |
| MediaPipe | Hand landmark detection |
| Webcam | Real-time video input |
| Unity UI | Game interface and visual elements |

## 📂 Project Structure

```text
Unity-Balloon-Pop-Game/
│
├── Assets/
│   ├── Scenes/
│   │   └── Main.unity
│   ├── Scripts/
│   │   ├── BalloonPopGame.cs
│   │   ├── HandTouchDetector.cs
│   │   ├── WebcamDisplay.cs
│   │   ├── WallScreenMapper.cs
│   │   └── DepthAnything/
│   │       └── DepthAnythingRunner.cs
│   └── Models/
│       └── DepthAnything/
│
├── Packages/
│   └── com.github.homuler.mediapipe/
│
├── ProjectSettings/
│
├── .gitignore
└── README.md
```

## 💻 Requirements

Before opening the project, make sure you have:

- Windows 10 or Windows 11.
- Unity Hub.
- Unity Editor **2022.3.33f1**.
- A working webcam.
- Git (optional, if cloning the repository).

## 🚀 Installation and Setup

### 1. Clone the Repository

Open PowerShell or a terminal and execute:

```bash
git clone https://github.com/NourAlHek12/Unity-Balloon-Pop-Game.git
```

### 2. Open the Project in Unity

1. Open Unity Hub.
2. Select **Add → Add project from disk**.
3. Select the cloned `Unity-Balloon-Pop-Game` folder.
4. Open the project using Unity **2022.3.33f1**.
5. Allow Unity to import assets and compile scripts.

### 3. Open the Game Scene

Navigate to:

```text
Assets/Scenes/Main.unity
```

Open the `Main` scene.

### 4. Run the Game

1. Make sure your webcam is connected.
2. Press the **Play** button in Unity.
3. Allow webcam access if requested.
4. Place your hand in front of the webcam.
5. Move your index fingertip over the balloons to pop them.

## 🖐️ How It Works

The interaction pipeline follows these steps:

1. **Webcam Input:** Unity captures live video from the webcam.
2. **Hand Detection:** MediaPipe processes the video and detects hand landmarks.
3. **Fingertip Tracking:** The application identifies the index fingertip.
4. **Coordinate Mapping:** The fingertip position is mapped to the game interface.
5. **Collision / Interaction:** The game checks whether the fingertip overlaps a balloon.
6. **Balloon Popping:** When the interaction is detected, the balloon pops.

## 📌 Important Notes

- The project requires a webcam for hand tracking.
- The first Unity import may take several minutes.
- Do not delete the MediaPipe package or its required resources.
- Unity may regenerate folders such as `Library` automatically.
- The project was developed and tested using Unity 2022.3.33f1.
- The Depth Anything model is included in the repository for the project's depth-related experiments; the main balloon interaction uses direct index-fingertip tracking.

## 🔮 Future Improvements

- Add scoring and a timer system.
- Introduce multiple difficulty levels.
- Improve hand tracking performance and responsiveness.
- Add sound effects and visual animations.
- Support multiple hand gestures and interactions.
- Expand the game into a larger gesture-controlled experience.

## 👩‍💻 Developer

**Nour Al Hek**

Computer & Communication Engineering  
Software Engineering | Unity | AR/XR | Computer Vision | AI

GitHub: https://github.com/NourAlHek12

---

*Developed as an interactive computer vision and Unity game project.*
