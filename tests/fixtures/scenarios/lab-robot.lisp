(in-package :shop-user)
;;; Lisp twin of tests/Shop3.Scenarios/Domains/LabRobotDomain.cs and the problems in
;;; tests/Shop3.Scenarios/LabRobotScenarios.cs. Keep the three in step: the C# scenarios assert that the
;;; builder domain prints exactly the lab-robot.<case>.expected files generated from this file, and
;;; Shop3.OracleTests checks the port against the same files when it loads this text.
;;;
;;; Positions are p-<rack>-<row>-<col>-<level>-<slot> (racks 1-16, rows 1-8, cols 1-2, levels 1-8, slots 1-8),
;;; labware lw-<n>; as in scripts/bench/gen-lab.py, but numbered from 1.

;;; Which robot can reach which rack. The C# domain uses a lambda (LabRobotDomain.CanReach); SBCL uses this
;;; function, and the port's text loader registers the C# twin from tests/Shop3.OracleTests/FixtureFunctions.cs.
;;; Only rack positions P-<rack>-... and HOME are ever passed; anything without a rack number is unreachable.
(defun can-reach (robot position)
  "R1 serves racks 1-10, R2 racks 7-16 (both reach 7-10)."
  (let ((rack (parse-integer (symbol-name position) :start 2 :junk-allowed t)))
    (and rack
         (cond ((string= (symbol-name robot) "R1") (<= 1 rack 10))
               ((string= (symbol-name robot) "R2") (<= 7 rack 16))))))

(defdomain lab-robot
  ((:operator (!move-arm ?robot ?from ?to)
     ((arm-at ?robot ?from))
     ((arm-at ?robot ?from))
     ((arm-at ?robot ?to)))
   (:operator (!pick ?robot ?lw ?pos)
     ((arm-at ?robot ?pos) (at ?lw ?pos) (gripper-free ?robot))
     ((at ?lw ?pos) (gripper-free ?robot))
     ((holding ?robot ?lw) (empty ?pos)))
   (:operator (!place ?robot ?lw ?pos)
     ((arm-at ?robot ?pos) (holding ?robot ?lw) (empty ?pos))
     ((holding ?robot ?lw) (empty ?pos))
     ((at ?lw ?pos) (gripper-free ?robot)))

   (:method (go-to ?robot ?to)
     already-there ((arm-at ?robot ?to))
                   ()
     move-arm ((arm-at ?robot ?from))
              ((!move-arm ?robot ?from ?to)))

   ;; No branch for an occupied destination or a busy gripper: the task fails, so there is no plan and the
   ;; system stops for a human. :first: the robot choice is final (see LabRobotDomain.cs).
   (:method (move-labware ?lw ?dest)
     pick-and-place
     (:first (at ?lw ?src) (empty ?dest)
             (robot ?robot) (gripper-free ?robot)
             (call can-reach '?robot '?src) (call can-reach '?robot '?dest))
     ((go-to ?robot ?src) (!pick ?robot ?lw ?src)
      (go-to ?robot ?dest) (!place ?robot ?lw ?dest)))

   ;; Greedy: the first request doable now; no plan when requests remain but none is doable (the done guard).
   ;; Why greedy is safe here: see LabRobotDomain.cs.
   (:method (move-all)
     next (:first (move-request ?lw ?dest) (not (at ?lw ?dest)) (empty ?dest))
          ((move-labware ?lw ?dest) (move-all))
     done ((not (and (move-request ?lw ?dest) (not (at ?lw ?dest)))))
          ())))

(defproblem single-move lab-robot
  ((robot r1) (arm-at r1 home) (gripper-free r1)
   (at lw-1 p-1-1-1-1-1) (empty p-1-1-1-1-2))
  ((move-labware lw-1 p-1-1-1-1-2)))

(defproblem gripper-busy lab-robot
  ((robot r1) (arm-at r1 home) (holding r1 lw-9)
   (at lw-1 p-1-1-1-1-1) (empty p-1-1-1-1-2))
  ((move-labware lw-1 p-1-1-1-1-2)))

(defproblem gripper-busy-other-robot lab-robot
  ((robot r1) (arm-at r1 home) (holding r1 lw-9)
   (robot r2) (arm-at r2 home) (gripper-free r2)
   (at lw-1 p-8-1-1-1-1) (empty p-8-1-1-1-2))
  ((move-labware lw-1 p-8-1-1-1-2)))

(defproblem destination-occupied lab-robot
  ((robot r1) (arm-at r1 home) (gripper-free r1)
   (at lw-1 p-1-1-1-1-1) (at lw-2 p-1-1-1-1-2))
  ((move-labware lw-1 p-1-1-1-1-2)))

(defproblem two-moves-in-order lab-robot
  ((robot r1) (arm-at r1 home) (gripper-free r1)
   (at lw-1 p-1-1-1-1-1) (at lw-2 p-1-1-1-1-2) (empty p-1-1-1-1-3)
   (move-request lw-2 p-1-1-1-1-1) (move-request lw-1 p-1-1-1-1-3))
  ((move-all)))

(defproblem choose-reachable-robot lab-robot
  ((robot r1) (arm-at r1 home) (gripper-free r1)
   (robot r2) (arm-at r2 home) (gripper-free r2)
   (at lw-1 p-12-1-1-1-1) (empty p-12-1-1-1-2))
  ((move-labware lw-1 p-12-1-1-1-2)))

(defproblem two-moves-blocked lab-robot
  ((robot r1) (arm-at r1 home) (gripper-free r1)
   (at lw-1 p-1-1-1-1-1) (at lw-2 p-1-1-1-1-2) (empty p-1-1-1-1-3) (at lw-3 p-1-1-1-1-4)
   (move-request lw-1 p-1-1-1-1-3) (move-request lw-2 p-1-1-1-1-4))
  ((move-all)))
