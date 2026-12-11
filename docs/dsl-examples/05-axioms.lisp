;;; 5장. axiom — "state에 적지 않은 사실을 규칙으로 끌어내려면?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/05-axioms.lisp
;;;
;;; (:- 머리 조건)은 "조건이 참이면 머리도 참"이라는 규칙이다. state에는 저장되지 않고,
;;; precondition에서 물어볼 때마다 계산된다. 갈래를 여러 개 두면 "이거나 저거"가 된다.
;;; 4장에 axiom 둘을 더했다:
;;;   delivered — 상자가 목적지에 있다 (조건에 이름 붙이기)
;;;   reachable — 한 번에, 또는 aisle을 거쳐 갈 수 있다 (갈래 둘)
;;; 새 상자 box3은 아무 데도 이어지지 않은 cold-room에 있어서 reachable이 아니다.
;;; 그래서 fetch-all은 box3을 건너뛰고 끝난다.

(in-package :shop-user)

(defdomain warehouse-05
  (
   (:operator (!move ?r ?from ?to)
              ((at ?r ?from) (connected ?from ?to))
              ((at ?r ?from))
              ((at ?r ?to)))

   (:operator (!pick-up ?r ?b ?room)
              ((at ?r ?room) (at ?b ?room) (hand-empty ?r))
              ((at ?b ?room) (hand-empty ?r))
              ((holding ?r ?b)))

   (:operator (!drop ?r ?b ?room)
              ((at ?r ?room) (holding ?r ?b))
              ((holding ?r ?b))
              ((at ?b ?room) (hand-empty ?r)))

   ;; (:method 머리  갈래이름 precondition subtask들  갈래이름 precondition subtask들 ...)
   ;; 갈래는 if / else if처럼 동작한다: 위에서부터 precondition을 보고, 처음 맞는 갈래 하나만 쓴다.
   ;; 그 갈래로 쪼갠 길이 나중에 막혀도 다음 갈래로 돌아가지 않는다.
   ;; (돌아가서 다른 선택지를 시도하게 하려면 :method를 따로 정의한다 — 7장)
   (:method (go-to ?r ?to)
            already-there                       ; 이미 거기 있으면 할 일 없음
            ((at ?r ?to))
            ()
            one-step                            ; 바로 이어진 방
            ((at ?r ?from) (connected ?from ?to))
            ((!move ?r ?from ?to))
            via-aisle                           ; aisle을 거쳐서
            ((at ?r ?from) (connected ?from aisle) (connected aisle ?to))
            ((!move ?r ?from aisle) (!move ?r aisle ?to)))

   (:method (fetch ?b ?to)
            ((robot ?r) (at ?b ?from))
            ((go-to ?r ?from)
             (!pick-up ?r ?b ?from)
             (go-to ?r ?to)
             (!drop ?r ?b ?to)))

   ;; (:- 머리 [갈래이름] 조건 [갈래이름] 조건 ...)
   (:- (delivered ?b)
       ((destination ?b ?to) (at ?b ?to)))

   (:- (reachable ?a ?b)
       direct ((connected ?a ?b))
       via-aisle ((connected ?a aisle) (connected aisle ?b)))

   (:method (fetch-all)
            next
            ((destination ?b ?to) (not (delivered ?b))
             (at ?b ?from) (reachable ?from ?to))
            ((fetch ?b ?to) (fetch-all))
            done
            ()
            ())))

(defproblem ch05 warehouse-05
  ((robot r1) (at r1 dock) (hand-empty r1)
   (at box1 shelf-a) (destination box1 packing)
   (at box2 shelf-b) (destination box2 packing)
   (at box3 cold-room) (destination box3 packing)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle)
   (connected aisle packing) (connected packing aisle)
   (connected shelf-a packing) (connected packing shelf-a))
  ((fetch-all)))
