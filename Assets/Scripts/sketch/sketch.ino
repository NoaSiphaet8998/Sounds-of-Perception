const int sensorPin = A0;
const int threshold = 50;
const unsigned long debounceDelay = 120;

unsigned long lastTapTime = 0;

void setup() {
  Serial.begin(9600);
}

void loop() {
  int sensorValue = analogRead(sensorPin);

  if (sensorValue > threshold) {
    unsigned long currentTime = millis();
    
    if (currentTime - lastTapTime > debounceDelay) {
      Serial.print("TAP:");
      Serial.println(sensorValue);
      Serial.flush();
      
      lastTapTime = currentTime;
    }
  }
}