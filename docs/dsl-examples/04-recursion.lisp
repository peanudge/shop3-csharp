;;; 4장. 재귀 — "개수를 모르는 일을 '다 될 때까지' 반복하려면?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/04-recursion.lisp
;;;
;;; SHOP3에는 loop 문법이 없다. method가 subtask 끝에 자기 자신을 다시 넣어 반복하고,
;;; 더 할 일이 없을 때 subtask가 빈 갈래로 끝낸다.
;;; 3장의 domain에 fetch-all 하나만 더했다.

(in-package :shop-user)

(defdomain warehouse-04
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

   ;; 상자 하나를 ?to로 옮기기. 갈래가 하나면 이름을 생략해도 된다.
   (:method (fetch ?b ?to)
            ((robot ?r) (at ?b ?from))
            ((go-to ?r ?from)
             (!pick-up ?r ?b ?from)
             (go-to ?r ?to)
             (!drop ?r ?b ?to)))

   ;; 목적지에 아직 없는 상자가 있으면: 그걸 옮기고, 다시 fetch-all
   ;; 없으면: 빈 subtask () — 반복 끝
   (:method (fetch-all)
            next
            ((destination ?b ?to) (not (at ?b ?to)))
            ((fetch ?b ?to) (fetch-all))
            done
            ()
            ())))

(defproblem ch04 warehouse-04
  ((robot r1) (at r1 dock) (hand-empty r1)
   (at box1 shelf-a) (destination box1 packing)
   (at box2 shelf-b) (destination box2 packing)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle)
   (connected aisle packing) (connected packing aisle)
   (connected shelf-a packing) (connected packing shelf-a))  ; 마지막 줄은 지름길
  ((fetch-all)))
