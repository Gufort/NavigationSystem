using System;
using System.Collections.Generic;

namespace Navigation
{
    public static class NavigationRules
    {
        private static Condition Is(Variable input, string name)
        {
            var term = input.Get(name);
            return new Condition(input.Name + "." + name, () => term.Degree);
        }

        private static Condition Rising(string name, Func<float> value, float start, float full) =>
            new(name, () => Math.Clamp((value() - start) / (full - start), 0, 1));

        public static Rule[] Create(FuzzyController car)
        {
            var rules = new List<Rule>();
            // Сначала промежуточные заключения, затем правила управления.
            // Один и тот же факт может подтверждаться несколькими правилами.
            Condition Infer(string id, string description, Condition when, Fact result = null)
            {
                result ??= new Fact(id);
                rules.Add(new Rule(id, description, when, 1, result));
                return new Condition(result.Name, () => result.Degree);
            }

            var close = Is(car.Front, "Near");
            var ahead = Is(car.Front, "Medium");
            var clear = Is(car.Front, "Far");
            var left = Is(car.Left, "Near");
            var right = Is(car.Right, "Near");
            var behind = Is(car.Rear, "Near");
            var near = Is(car.Goal, "Near");
            var far = Is(car.Goal, "Far");
            var arrived = Infer("arrived", "Цель в пределах радиуса остановки",
                !Rising("Goal.Outside", () => car.Goal.Value / car.ArrivalDistance, 1, 1.02f), car.Parked);
            var stop = arrived | Is(car.Goal, "Arrived");

            // При равном зазоре предпочтение слева. Косая стена видна ближе
            // на одном из двух лучей ±30°, поэтому поворачиваем от неё.
            var distant = Rising("Goal.Remote", () => car.Goal.Value / car.Range, 1.7f, 2.2f);
            var equal = !Rising("Sides.EqualError", () => Math.Abs(car.Left.Value - car.Right.Value), .03f, .18f);
            var leftRoom = Rising("Left.Wider", () => car.Left.Value - car.Right.Value, -.08f, .08f);
            var goalLeft = Rising("Angle.Positive", () => car.Angle.Value, -1, 0);
            var rearLeft = Rising("RearLeft.Wider", () => car.Distances[9] - car.Distances[1], -.2f, -.02f);
            var side = (equal & rearLeft) | (!equal & leftRoom);
            var leftOpen = Rising("LeftDiagonal.Wider", () => car.Distances[6] - car.Distances[4], -.18f, .06f);
            var oblique = Rising("Diagonals.Different",
                () => Math.Abs(car.Distances[6] - car.Distances[4]), .05f, .35f)
                & !(distant & Rising("Sides.Open", () => Math.Max(car.Left.Value, car.Right.Value), 2.45f, 2.85f));
            var passLeft = Infer("choose-left", "Свободнее слева",
                (oblique & leftOpen) | (!oblique & side), car.BypassLeft);
            var passRight = Infer("choose-right", "Свободнее справа", !passLeft, car.BypassRight);
            var obstacle = Rising("Front.Obstacle", () => 1 - clear.Evaluate(), 0, .12f);
            var across = Rising("Angle.Across", () => Math.Abs(car.Angle.Value), 18, 55);
            var onLeft = !Is(car.Left, "Far") & goalLeft;
            var onRight = !Is(car.Right, "Far") & !goalLeft;
            var wall = Infer("wall", "Между целью и машиной боковая стена",
                across & (onLeft | onRight) & Is(car.Center, "Far"), car.Wall);

            var rearFree = Rising("RearAxis.Free", () => car.RearAxis, .95f, 1.2f) &
                !Rising("Rear.Blocked", behind.Evaluate, .35f, .5f);
            var tight = !Rising("Front.TurnSpace", () => car.Front.Value, .82f, .98f)
                & !Rising("Nose.Clear", () => car.Center.Value, 1.15f, 1.65f);

            // Для каждого сектора проверяем дальность обоих лучей и угол до цели.
            var nearby = !Rising("Goal.Distant", () => car.Goal.Value / car.Range, 1.6f, 1.8f);
            var inView = !Rising("Angle.Behind", () => Math.Abs(car.Angle.Value), 100, 110);
            var leftSpace = Rising("Left.Space", () => car.Left.Value, .8f, .9f);
            var rightSpace = Rising("Right.Space", () => car.Right.Value, .8f, .9f);
            var space = (leftSpace & rightSpace) | (goalLeft & leftSpace) | (!goalLeft & rightSpace);
            var scan = Infer("scan", "Искать проход со стороны цели",
                nearby & inView & space & (wall | obstacle));
            var gap = new Condition("Gap", () => car.Gap.Degree);
            var sectors = new Condition[8];
            for (int i = 0; i < sectors.Length; i++)
            {
                int index = i + 1;
                int bearing = 30 * i - 105;
                var reaches = Rising("Rays.Clear", () =>
                    Math.Min(car.Distances[index], car.Distances[index + 1]) - Math.Min(car.Range, car.Goal.Value), -.12f, 0);
                var toward = !Rising("Sector.OffAxis", () => Math.Abs(car.Angle.Value - bearing), 22, 28);
                var sector = new Fact($"Opening {bearing}°");
                rules.Add(new Rule($"gap-{i}", $"Проём в секторе {bearing}°", scan & reaches & toward, 1, sector, car.Gap));
                sectors[i] = new Condition(sector.Name, () => sector.Degree);
            }

            var slow = car.Drive.Get("Drive.Slow");
            var transverse = Rising("Goal.Transverse", () => Math.Abs(car.Angle.Value), 38, 38.4f);
            var turned = Rising("Goal.BehindSide", () => Math.Abs(car.Angle.Value), 78, 78.4f);
            var leftBlocked = !Rising("Left.Corner", () => Math.Min(car.Distances[6],car.Distances[7]), 1.65f, 2.15f);
            var rightBlocked = !Rising("Right.Corner", () => Math.Min(car.Distances[4],car.Distances[3]), 1.65f, 2.15f);
            var corner = Infer("pocket", "Глухой угол со стороны цели",
                !gap & distant & transverse & ((goalLeft & leftBlocked) | (!goalLeft & rightBlocked)));
            var pocket = corner & !turned;
            var pivot = !gap & distant & Rising("Goal.Cross", () => Math.Abs(car.Angle.Value), 38.4f, 38.6f)
                & !Rising("Goal.Exit", () => Math.Abs(car.Angle.Value), 79, 79.2f);
            var reverse = Infer("back-out", "Отойти, если не хватает места для поворота",
                !stop & rearFree & (tight | pocket), car.Reverse);
            var medium = car.Drive.Get("Drive.Medium");
            var fast = car.Drive.Get("Drive.Fast");
            var back = car.Drive.Get("Drive.Reverse");
            var neutral = car.Drive.Get("Drive.Neutral");
            var straight = car.Steering.Get("Steering.Straight");
            var turnLeft = car.Steering.Get("Steering.Left");
            var turnRight = car.Steering.Get("Steering.Right");
            var hardLeft = car.Steering.Get("Steering.SharpLeft");
            var hardRight = car.Steering.Get("Steering.SharpRight");
            var none = car.Brake.Get("Brake.None");
            var soft = car.Brake.Get("Brake.Soft");
            var hard = car.Brake.Get("Brake.Hard");

            var forward = !reverse & !stop;
            var wideLeft = Rising("Left.Open", () => car.Left.Value / car.Range, .9f, 1);
            var wideRight = Rising("Right.Open", () => car.Right.Value / car.Range, .9f, 1);
            var early = !Rising("Center.Distant", () => car.Center.Value / car.Range, .80f, 1)
                | (distant & (!Rising("Front.Distant", () => car.Front.Value / car.Range, .9f, 1)
                    | (wideLeft & !wideRight & Is(car.Rear, "Far"))
                    | (wideRight & !wideLeft & Is(car.Rear, "Far"))
                    | (wideLeft & wideRight & across & !Rising("Rear.Distant", () => car.Rear.Value / car.Range, .9f, 1))));
            var cruise = forward & clear & !wall & !gap & !early;
            var seek = cruise & !(left | right);
            var follow = forward & wall & !gap & !corner;
            var avoid = forward & !wall & !gap & (early | ahead | close);
            var bend = Is(car.Angle, "SharpLeft") | Is(car.Angle, "SharpRight");
            var gapLeft = sectors[4] | sectors[5] | sectors[6] | sectors[7];
            var gapRight = sectors[0] | sectors[1] | sectors[2] | sectors[3];
            var backLeft = (gap & gapLeft) | (!gap & !pocket & passLeft) | (pocket & !goalLeft);
            var backRight = (gap & gapRight) | (!gap & !pocket & passRight) | (pocket & goalLeft);
            rules.AddRange(new Rule[]
            {
                new("stop", "Цель достигнута", stop, 1, neutral, straight, hard),
                new("exit-left", "Выход слева", forward & corner & !goalLeft, 1, medium, none),
                new("exit-right", "Выход справа", forward & corner & goalLeft, 1, medium, none),
                new("pivot-l", "Поворот слева", !stop & corner & ((pivot & goalLeft) | (!pivot & !goalLeft)), 1, hardLeft),
                new("pivot-r", "Поворот справа", !stop & corner & ((pivot & !goalLeft) | (!pivot & goalLeft)), 1, hardRight),
                new("approach", "Плавный подъезд к цели", forward & near & !close, 1, slow, soft),
                new("danger", "Препятствие вплотную", forward & close, 1, neutral, hard),
                new("caution", "Замедлиться перед препятствием", forward & ahead, 1, slow, soft),
                new("prepare", "Начать поворот заранее", forward & early & clear & far, 1, medium, none),
                new("gap", "Пройти через проём к цели", forward & gap & clear & far, 1, medium, none),
                new("open", "Свободный путь", cruise & far & !bend, 1, fast, none),
                new("bend", "Замедлиться на повороте", cruise & far & bend, 1, medium, none),
                new("left-wall", "Отойти от левой стены", cruise & left & !right, 1, turnRight),
                new("right-wall", "Отойти от правой стены", cruise & right & !left, 1, turnLeft),
                new("corridor", "Узкий проход", cruise & left & right, 1, straight),
                new("pass-left", "Объезд слева", avoid & passLeft, 1, hardLeft),
                new("pass-right", "Объезд справа", avoid & passRight, 1, hardRight),
                new("rear-stop", "Сзади препятствие", reverse & behind, 1, neutral, straight, hard),
                new("rear-slow", "Замедлиться при отходе", reverse & Is(car.Rear, "Medium"), 1, soft),
                new("reverse", "Отъехать", reverse & !behind, 1, back, none),
                new("back-left", "Отъехать, разворачивая нос влево", reverse & !behind & backLeft & !corner, 1, hardRight),
                new("back-right", "Отъехать, разворачивая нос вправо", reverse & !behind & backRight & !corner, 1, hardLeft),
                new("trace", "Двигаться вдоль стены", follow & clear & far, 1, medium, none)
            });

            void Steer(string id, Condition when, Variable angle)
            {
                rules.Add(new Rule(id + "-straight", "Держать курс", when & Is(angle, "Aligned"), 1, straight));
                rules.Add(new Rule(id + "-left", "Курс влево", when & Is(angle, "Left"), 1, turnLeft));
                rules.Add(new Rule(id + "-right", "Курс вправо", when & Is(angle, "Right"), 1, turnRight));
                rules.Add(new Rule(id + "-sharp-left", "Круто влево", when & Is(angle, "SharpLeft"), 1, hardLeft));
                rules.Add(new Rule(id + "-sharp-right", "Круто вправо", when & Is(angle, "SharpRight"), 1, hardRight));
            }

            Steer("goal", seek, car.Angle);
            var inside = !Rising("Goal.BeyondRange", () => car.Goal.Value / car.Range, .95f, 1.05f);
            Steer("approach", forward & gap & inside, car.ApproachAngle);
            var enter = forward & !inside;
            rules.Add(new Rule("enter-left", "Войти в проём слева", enter & sectors[4], 1, turnLeft));
            rules.Add(new Rule("enter-right", "Войти в проём справа", enter & sectors[3], 1, turnRight));
            rules.Add(new Rule("enter-hard-left", "Повернуть в левый проход",
                enter & (sectors[5] | sectors[6] | sectors[7]), 1, hardLeft));
            rules.Add(new Rule("enter-hard-right", "Повернуть в правый проход",
                enter & (sectors[0] | sectors[1] | sectors[2]), 1, hardRight));

            var centerClear = Is(car.Center, "Far");
            rules.Add(new Rule("corner-left", "Препятствие по центру, объезд слева", follow & !centerClear & passLeft, 1, hardLeft));
            rules.Add(new Rule("corner-right", "Препятствие по центру, объезд справа", follow & !centerClear & passRight, 1, hardRight));

            // Поперечные зазоры измерены впереди машины по лучам 30° и 60°.
            float offset = .36f * car.Range;
            float scale = .12f * car.Range;
            void Trace(string id, Condition side, Func<float> error)
            {
                var tracking = follow & centerClear & side;
                var toLeft = Rising(id + ".Left", error, 0, .25f * scale);
                var toRight = Rising(id + ".Right", () => -error(), 0, .25f * scale);
                var sharp = Rising(id + ".Sharp", () => Math.Abs(error()), .42f * scale, 1.6f * scale);
                rules.Add(new Rule(id + "-hold", "Сохранять зазор", tracking & !(toLeft | toRight), 1, straight));
                rules.Add(new Rule(id + "-left", "Поправка влево", tracking & toLeft & !sharp, 1, turnLeft));
                rules.Add(new Rule(id + "-right", "Поправка вправо", tracking & toRight & !sharp, 1, turnRight));
                rules.Add(new Rule(id + "-hard-left", "Обогнуть угол влево", tracking & toLeft & sharp, 1, hardLeft));
                rules.Add(new Rule(id + "-hard-right", "Обогнуть угол вправо", tracking & toRight & sharp, 1, hardRight));
            }
            Trace("right-edge", !goalLeft, () => Math.Min(offset, car.LeftGap) - car.RightGap);
            Trace("left-edge", goalLeft, () => car.LeftGap - Math.Min(offset, car.RightGap));
            return rules.ToArray();
        }
    }
}
